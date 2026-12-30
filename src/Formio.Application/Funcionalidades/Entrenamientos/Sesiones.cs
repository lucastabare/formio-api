using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Entrenamientos;

public sealed record SerieDto(Guid Id, Guid RutinaEjercicioId, string Clave, string Nombre, int NumeroSerie, decimal? PesoKg, int? Reps, int? DuracionSeg, DateTime FechaHora);

public sealed record SesionDto(
    Guid Id,
    DateOnly Fecha,
    string CodigoRutina,
    int Semana,
    EstadoSesion Estado,
    DateTime FechaHoraInicio,
    DateTime? FechaHoraFin,
    int? DuracionMin,
    string? Nota,
    IReadOnlyList<SerieDto> Series,
    RutinaDelDiaDto Rutina);

internal static class MapeoSesion
{
    public static async Task<SesionDto> ADtoAsync(SesionEntrenamiento sesion, IFormioDbContext db, ServicioRutinaDelDia rutinas, CancellationToken ct)
    {
        var nombres = await db.RutinaEjercicios.AsNoTracking()
            .Where(e => e.RutinaId == sesion.RutinaId)
            .ToDictionaryAsync(e => e.Id, e => e.Nombre, ct);
        var rutina = await rutinas.ResolverAsync(sesion.Fecha, ct, sesion.CodigoRutina);

        return new SesionDto(
            sesion.Id, sesion.Fecha, sesion.CodigoRutina, sesion.Semana, sesion.Estado, sesion.FechaHoraInicio,
            sesion.FechaHoraFin, sesion.DuracionMin, sesion.Nota,
            sesion.Series.OrderBy(s => s.FechaHora).Select(s => new SerieDto(
                s.Id, s.RutinaEjercicioId, s.Clave, nombres.GetValueOrDefault(s.RutinaEjercicioId, s.Clave),
                s.NumeroSerie, s.PesoKg, s.Reps, s.DuracionSeg, s.FechaHora)).ToList(),
            rutina);
    }

    public static Task<SesionEntrenamiento?> CargarAsync(IFormioDbContext db, Guid usuarioId, Guid id, CancellationToken ct) =>
        db.SesionesEntrenamiento.Include(s => s.Series).FirstOrDefaultAsync(s => s.Id == id && s.UsuarioId == usuarioId, ct);
}

public sealed record IniciarEntrenamientoComando(DateOnly? Fecha, string? CodigoRutina) : IRequest<Result<SesionDto>>;

public sealed class IniciarEntrenamientoValidador : AbstractValidator<IniciarEntrenamientoComando>
{
    public IniciarEntrenamientoValidador(IReloj reloj)
    {
        RuleFor(x => x.Fecha).Must(f => f is null || f <= reloj.Hoy).WithMessage("No se puede entrenar en el futuro.");
        RuleFor(x => x.CodigoRutina).MaximumLength(20);
    }
}

public sealed class IniciarEntrenamientoHandler(IFormioDbContext db, ServicioRutinaDelDia rutinas, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<IniciarEntrenamientoComando, Result<SesionDto>>
{
    public async Task<Result<SesionDto>> Handle(IniciarEntrenamientoComando request, CancellationToken cancellationToken)
    {
        var enCurso = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => s.UsuarioId == usuario.Id && s.Estado == EstadoSesion.EnCurso).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(cancellationToken);
        if (enCurso is not null)
        {
            return Error.Conflicto(CodigosError.SesionEnCurso, $"Ya hay una sesión en curso ({enCurso}). Finalizala primero.");
        }

        var plan = await Comunes.ExtensionesContexto.PlanActivoAsync(db, usuario.Id, cancellationToken);
        if (plan is null)
        {
            return Error.NoEncontrado(CodigosError.PlanNoEncontrado, "Todavía no hay un plan. Generalo con POST /api/plan/generar.");
        }

        var fecha = request.Fecha ?? reloj.Hoy;
        var dia = await rutinas.DiaAsync(fecha, cancellationToken);
        var rutina = string.IsNullOrWhiteSpace(request.CodigoRutina) ? dia?.Rutina : plan.Rutina(request.CodigoRutina.Trim(), fecha);
        if (rutina is null)
        {
            return Error.Conflicto(CodigosError.SinRutinaHoy,
                "Hoy es día de descanso. Si querés entrenar igual, indicá codigoRutina (A, B o Cardio).");
        }

        var semana = Math.Max(plan.SemanaVigente(fecha), 1);
        var sesion = SesionEntrenamiento.Iniciar(fecha, rutina, semana, reloj.Ahora);
        db.SesionesEntrenamiento.Add(sesion);
        await db.SaveChangesAsync(cancellationToken);
        return await MapeoSesion.ADtoAsync(sesion, db, rutinas, cancellationToken);
    }
}

public sealed record RegistrarSerieComando(Guid SesionId, Guid RutinaEjercicioId, decimal? PesoKg, int? Reps, int? DuracionSeg)
    : IRequest<Result<SesionDto>>;

public sealed class RegistrarSerieValidador : AbstractValidator<RegistrarSerieComando>
{
    public RegistrarSerieValidador()
    {
        RuleFor(x => x.RutinaEjercicioId).NotEmpty();
        RuleFor(x => x.PesoKg).InclusiveBetween(0m, 500m).When(x => x.PesoKg is not null);
        RuleFor(x => x.Reps).InclusiveBetween(1, 100).When(x => x.Reps is not null);
        RuleFor(x => x.DuracionSeg).InclusiveBetween(1, 7200).When(x => x.DuracionSeg is not null);
        RuleFor(x => x).Must(x => x.Reps is not null || x.DuracionSeg is not null)
            .WithName("reps").WithMessage("Indicá las reps o la duración.");
    }
}

public sealed class RegistrarSerieHandler(IFormioDbContext db, ServicioRutinaDelDia rutinas, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<RegistrarSerieComando, Result<SesionDto>>
{
    public async Task<Result<SesionDto>> Handle(RegistrarSerieComando request, CancellationToken cancellationToken)
    {
        var sesion = await MapeoSesion.CargarAsync(db, usuario.Id, request.SesionId, cancellationToken);
        if (sesion is null)
        {
            return Error.NoEncontrado(CodigosError.SesionNoEncontrada, "No existe esa sesión.");
        }

        var ejercicio = await db.RutinaEjercicios.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.RutinaEjercicioId, cancellationToken);
        if (ejercicio is null)
        {
            return Error.Validacion(CodigosError.EjercicioFueraDeRutina, "El ejercicio no es de la rutina de esta sesión.");
        }

        var resultado = sesion.RegistrarSerie(ejercicio, request.PesoKg, request.Reps, request.DuracionSeg, reloj.Ahora);
        if (resultado.EsFallido)
        {
            return resultado.Error;
        }

        db.SeriesEntrenamiento.Add(resultado.Value);
        await db.SaveChangesAsync(cancellationToken);
        return await MapeoSesion.ADtoAsync(sesion, db, rutinas, cancellationToken);
    }
}

public sealed record FinalizarEntrenamientoComando(Guid SesionId, string? Nota) : IRequest<Result<SesionDto>>;

public sealed class FinalizarEntrenamientoValidador : AbstractValidator<FinalizarEntrenamientoComando>
{
    public FinalizarEntrenamientoValidador() => RuleFor(x => x.Nota).MaximumLength(500);
}

public sealed class FinalizarEntrenamientoHandler(IFormioDbContext db, ServicioRutinaDelDia rutinas, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<FinalizarEntrenamientoComando, Result<SesionDto>>
{
    public async Task<Result<SesionDto>> Handle(FinalizarEntrenamientoComando request, CancellationToken cancellationToken)
    {
        var sesion = await MapeoSesion.CargarAsync(db, usuario.Id, request.SesionId, cancellationToken);
        if (sesion is null)
        {
            return Error.NoEncontrado(CodigosError.SesionNoEncontrada, "No existe esa sesión.");
        }

        var resultado = sesion.Finalizar(request.Nota, reloj.Ahora);
        if (resultado.EsFallido)
        {
            return resultado.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await MapeoSesion.ADtoAsync(sesion, db, rutinas, cancellationToken);
    }
}

public sealed record ObtenerSesionConsulta(Guid Id) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<SesionDto>>;

public sealed class ObtenerSesionHandler(IFormioDbContext db, ServicioRutinaDelDia rutinas, IUsuarioActual usuario)
    : IRequestHandler<ObtenerSesionConsulta, Result<SesionDto>>
{
    public async Task<Result<SesionDto>> Handle(ObtenerSesionConsulta request, CancellationToken cancellationToken)
    {
        var sesion = await db.SesionesEntrenamiento.AsNoTracking().Include(s => s.Series)
            .FirstOrDefaultAsync(s => s.Id == request.Id && s.UsuarioId == usuario.Id, cancellationToken);
        return sesion is null
            ? Error.NoEncontrado(CodigosError.SesionNoEncontrada, "No existe esa sesión.")
            : await MapeoSesion.ADtoAsync(sesion, db, rutinas, cancellationToken);
    }
}

public sealed class MarcarRecordatorioGymCumplidoHandler(ServicioRecordatorios recordatorios)
    : INotificationHandler<EntrenamientoCompletadoEvent>
{
    public Task Handle(EntrenamientoCompletadoEvent notification, CancellationToken cancellationToken) =>
        recordatorios.CumplirAsync(notification.Fecha, TipoRecordatorio.Gym, cancellationToken);
}

public sealed class ActualizarRachaHandler(ServicioRacha racha) : INotificationHandler<EntrenamientoCompletadoEvent>
{
    public Task Handle(EntrenamientoCompletadoEvent notification, CancellationToken cancellationToken) =>
        racha.RecalcularAsync(cancellationToken);
}
