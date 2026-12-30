using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Seguimiento;

public sealed record SinEntrenarDto(PersonaRefDto Alumno, int DiasSinEntrenar, DateOnly? UltimaSesion);

public sealed record PlanTerminadoDto(PersonaRefDto Alumno, PlanResumenDto Plan);

public sealed record LogroRecienteDto(PersonaRefDto Alumno, TipoLogro Tipo, string Titulo, DateTime Fecha);

public sealed record AdherenciaAlumnoDto(PersonaRefDto Alumno, int Hechas, int Planificadas, decimal? Pct);

public sealed record DashboardSeguimientoDto(
    int AlumnosActivos,
    AdherenciaDto Adherencia7d,
    IReadOnlyList<PersonaRefDto> SinPesajeHoy,
    IReadOnlyList<SinEntrenarDto> SinEntrenar,
    IReadOnlyList<PlanTerminadoDto> PlanesTerminados,
    IReadOnlyList<LogroRecienteDto> UltimosLogros,
    IReadOnlyList<AdherenciaAlumnoDto> PorAlumno);

/// <summary>Dashboard del profe (sus alumnos) o del admin (todos, o los de <c>ProfeId</c>).</summary>
public sealed record DashboardSeguimientoConsulta(Guid? ProfeId) : IRequest<Result<DashboardSeguimientoDto>>;

public sealed class DashboardSeguimientoHandler(
    IFormioDbContext db, IUsuarioActual actual, ServicioVisibilidad visibilidad, ResumenAlumnos resumen, IReloj reloj)
    : IRequestHandler<DashboardSeguimientoConsulta, Result<DashboardSeguimientoDto>>
{
    public const int DiasSinEntrenar = 3;
    public const int CantidadLogros = 10;

    public async Task<Result<DashboardSeguimientoDto>> Handle(DashboardSeguimientoConsulta request, CancellationToken cancellationToken)
    {
        var hoy = reloj.Hoy;
        var consulta = visibilidad.Alumnos().AsNoTracking().Where(u => u.Activo);
        if (actual.EsAdmin && request.ProfeId is { } profeId)
        {
            consulta = consulta.Where(u => u.ProfeId == profeId);
        }

        var alumnos = await consulta.OrderBy(u => u.Apellido).ThenBy(u => u.Nombre)
            .Select(u => new PersonaRefDto(u.Id, u.Nombre, u.Apellido)).ToListAsync(cancellationToken);
        var ids = alumnos.Select(a => a.Id).ToList();
        var porId = alumnos.ToDictionary(a => a.Id);

        var adherencias = await resumen.AdherenciaAsync(ids, cancellationToken);
        var planes = await resumen.PlanesAsync(ids, cancellationToken);
        var conPesajeHoy = (await db.Pesajes.AsNoTracking()
            .Where(p => ids.Contains(p.UsuarioId) && p.Fecha == hoy).Select(p => p.UsuarioId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var ultimasSesiones = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => ids.Contains(s.UsuarioId) && s.Estado == EstadoSesion.Completada)
            .GroupBy(s => s.UsuarioId)
            .Select(g => new { UsuarioId = g.Key, Fecha = g.Max(s => s.Fecha) })
            .ToDictionaryAsync(g => g.UsuarioId, g => g.Fecha, cancellationToken);
        var logros = await db.Logros.AsNoTracking()
            .Where(l => ids.Contains(l.UsuarioId))
            .OrderByDescending(l => l.Fecha)
            .Take(CantidadLogros)
            .Select(l => new { l.UsuarioId, l.Tipo, l.Titulo, l.Fecha })
            .ToListAsync(cancellationToken);

        var sinEntrenar = new List<SinEntrenarDto>();
        foreach (var (id, plan) in planes)
        {
            var ultima = ultimasSesiones.TryGetValue(id, out var fecha) ? fecha : (DateOnly?)null;
            var desde = ultima ?? plan.FechaInicio;
            var dias = hoy.DayNumber - desde.DayNumber;
            if (dias >= DiasSinEntrenar)
            {
                sinEntrenar.Add(new SinEntrenarDto(porId[id], dias, ultima));
            }
        }

        var hechas = adherencias.Values.Sum(a => a.Hechas);
        var planificadas = adherencias.Values.Sum(a => a.Planificadas);
        return new DashboardSeguimientoDto(
            alumnos.Count,
            AdherenciaDto.Calcular(hechas, planificadas),
            alumnos.Where(a => !conPesajeHoy.Contains(a.Id)).ToList(),
            sinEntrenar.OrderByDescending(s => s.DiasSinEntrenar).ThenBy(s => s.Alumno.Apellido).ToList(),
            planes.Where(p => p.Value.Terminado).Select(p => new PlanTerminadoDto(porId[p.Key], p.Value)).OrderBy(p => p.Alumno.Apellido).ToList(),
            logros.Select(l => new LogroRecienteDto(porId[l.UsuarioId], l.Tipo, l.Titulo, l.Fecha)).ToList(),
            alumnos.Select(a =>
            {
                var adherencia = adherencias.GetValueOrDefault(a.Id) ?? AdherenciaDto.Calcular(0, 0);
                return new AdherenciaAlumnoDto(a, adherencia.Hechas, adherencia.Planificadas, adherencia.Pct);
            }).ToList());
    }
}

// ---------- Ficha ----------

public sealed record RachaFichaDto(int Actual, int Mejor, DateOnly? UltimaFecha);

public sealed record FichaAlumnoDto(UsuarioDto Usuario, PerfilDto? Perfil, RachaFichaDto Gym, RachaFichaDto Actividad);

public sealed record FichaAlumnoConsulta(Guid AlumnoId) : IRequest<Result<FichaAlumnoDto>>;

public sealed class FichaAlumnoHandler(IFormioDbContext db, ServicioVisibilidad visibilidad, ServicioUsuarios usuarios, EjecutorComoAlumno ejecutor)
    : IRequestHandler<FichaAlumnoConsulta, Result<FichaAlumnoDto>>
{
    public async Task<Result<FichaAlumnoDto>> Handle(FichaAlumnoConsulta request, CancellationToken cancellationToken)
    {
        var alumno = await visibilidad.AlumnoAsync(request.AlumnoId, cancellationToken);
        if (alumno is null)
        {
            return Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe ese alumno o no es tuyo.");
        }

        var perfil = await ejecutor.EnviarAsync(alumno.Id, new ObtenerPerfilConsulta(), cancellationToken);
        var rachas = await db.Rachas.AsNoTracking().Where(r => r.UsuarioId == alumno.Id).ToListAsync(cancellationToken);
        RachaFichaDto Racha(TipoRacha tipo) => rachas.FirstOrDefault(r => r.Tipo == tipo) is { } r
            ? new RachaFichaDto(r.Actual, r.Mejor, r.UltimaFecha)
            : new RachaFichaDto(0, 0, null);

        return new FichaAlumnoDto(
            await usuarios.MapearAsync(alumno, cancellationToken),
            perfil.EsExitoso ? perfil.Value : null,
            Racha(TipoRacha.Gym),
            Racha(TipoRacha.Actividad));
    }
}

// ---------- Notas privadas ----------

public sealed record NotaAlumnoDto(Guid Id, string Texto, PersonaRefDto? Autor, bool Editable, DateTime FechaCreacion, DateTime? FechaModificacion);

public sealed record ListarNotasAlumnoConsulta(Guid AlumnoId) : IRequest<Result<IReadOnlyList<NotaAlumnoDto>>>;

public sealed record CrearNotaAlumnoComando(Guid AlumnoId, string Texto) : IRequest<Result<NotaAlumnoDto>>;

public sealed record EditarNotaAlumnoComando(Guid AlumnoId, Guid NotaId, string Texto) : IRequest<Result<NotaAlumnoDto>>;

public sealed record EliminarNotaAlumnoComando(Guid AlumnoId, Guid NotaId) : IRequest<Result>;

public sealed class CrearNotaAlumnoValidador : AbstractValidator<CrearNotaAlumnoComando>
{
    public CrearNotaAlumnoValidador() => RuleFor(x => x.Texto).ReglaNota();
}

public sealed class EditarNotaAlumnoValidador : AbstractValidator<EditarNotaAlumnoComando>
{
    public EditarNotaAlumnoValidador() => RuleFor(x => x.Texto).ReglaNota();
}

internal static class ReglasNotas
{
    public static IRuleBuilderOptions<T, string> ReglaNota<T>(this IRuleBuilder<T, string> regla) =>
        regla.Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Escribí la nota.")
            .MaximumLength(NotaAlumno.MaxTexto).WithMessage($"La nota puede tener hasta {NotaAlumno.MaxTexto} caracteres.");
}

public sealed class NotasAlumno(IFormioDbContext db, IUsuarioActual actual, ServicioVisibilidad visibilidad, IReloj reloj) :
    IRequestHandler<ListarNotasAlumnoConsulta, Result<IReadOnlyList<NotaAlumnoDto>>>,
    IRequestHandler<CrearNotaAlumnoComando, Result<NotaAlumnoDto>>,
    IRequestHandler<EditarNotaAlumnoComando, Result<NotaAlumnoDto>>,
    IRequestHandler<EliminarNotaAlumnoComando, Result>
{
    private static Error AlumnoNoEncontrado => Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe ese alumno o no es tuyo.");

    private static Error NotaNoEncontrada => Error.NoEncontrado(CodigosError.NotaNoEncontrada, "No existe esa nota.");

    private static Error SoloElAutor => Error.Prohibido(CodigosError.SinPermiso, "Solo quien escribió la nota (o un admin) la puede cambiar.");

    public async Task<Result<IReadOnlyList<NotaAlumnoDto>>> Handle(ListarNotasAlumnoConsulta request, CancellationToken cancellationToken)
    {
        if (!await visibilidad.PuedeVerAlumnoAsync(request.AlumnoId, cancellationToken))
        {
            return AlumnoNoEncontrado;
        }

        var notas = await db.NotasAlumno.AsNoTracking()
            .Where(n => n.AlumnoId == request.AlumnoId)
            .OrderByDescending(n => n.FechaCreacion)
            .ToListAsync(cancellationToken);
        var autores = await AutoresAsync(notas.Select(n => n.AutorId), cancellationToken);
        return notas.Select(n => Dto(n, autores)).ToList();
    }

    public async Task<Result<NotaAlumnoDto>> Handle(CrearNotaAlumnoComando request, CancellationToken cancellationToken)
    {
        if (!await visibilidad.PuedeVerAlumnoAsync(request.AlumnoId, cancellationToken))
        {
            return AlumnoNoEncontrado;
        }

        var nota = NotaAlumno.Crear(request.AlumnoId, actual.Id, request.Texto, reloj.UtcAhora);
        db.NotasAlumno.Add(nota);
        await db.SaveChangesAsync(cancellationToken);
        return Dto(nota, await AutoresAsync([nota.AutorId], cancellationToken));
    }

    public async Task<Result<NotaAlumnoDto>> Handle(EditarNotaAlumnoComando request, CancellationToken cancellationToken)
    {
        var nota = await EditableAsync(request.AlumnoId, request.NotaId, cancellationToken);
        if (nota.EsFallido)
        {
            return nota.Error;
        }

        nota.Value.Editar(request.Texto, reloj.UtcAhora);
        await db.SaveChangesAsync(cancellationToken);
        return Dto(nota.Value, await AutoresAsync([nota.Value.AutorId], cancellationToken));
    }

    public async Task<Result> Handle(EliminarNotaAlumnoComando request, CancellationToken cancellationToken)
    {
        var nota = await EditableAsync(request.AlumnoId, request.NotaId, cancellationToken);
        if (nota.EsFallido)
        {
            return nota.Error;
        }

        db.NotasAlumno.Remove(nota.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Exito();
    }

    private async Task<Result<NotaAlumno>> EditableAsync(Guid alumnoId, Guid notaId, CancellationToken ct)
    {
        if (!await visibilidad.PuedeVerAlumnoAsync(alumnoId, ct))
        {
            return AlumnoNoEncontrado;
        }

        var nota = await db.NotasAlumno.FirstOrDefaultAsync(n => n.Id == notaId && n.AlumnoId == alumnoId, ct);
        if (nota is null)
        {
            return NotaNoEncontrada;
        }

        return actual.EsAdmin || nota.AutorId == actual.Id ? nota : SoloElAutor;
    }

    private bool PuedeEditar(NotaAlumno nota) => actual.EsAdmin || nota.AutorId == actual.Id;

    private NotaAlumnoDto Dto(NotaAlumno n, IReadOnlyDictionary<Guid, PersonaRefDto> autores) =>
        new(n.Id, n.Texto, autores.GetValueOrDefault(n.AutorId), PuedeEditar(n), n.FechaCreacion, n.FechaModificacion);

    private Task<Dictionary<Guid, PersonaRefDto>> AutoresAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        return db.Usuarios.AsNoTracking()
            .Where(u => lista.Contains(u.Id))
            .Select(u => new PersonaRefDto(u.Id, u.Nombre, u.Apellido))
            .ToDictionaryAsync(u => u.Id, ct);
    }
}
