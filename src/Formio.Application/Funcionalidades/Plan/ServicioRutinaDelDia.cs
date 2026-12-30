using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Plan;

public sealed record RutinaRefDto(Guid Id, string Codigo, string Nombre);

public sealed record EjercicioDelDiaDto(
    Guid RutinaEjercicioId,
    string Clave,
    string Nombre,
    Guid? EjercicioId,
    TipoEjercicioPlan Tipo,
    int Series,
    int? RepsMin,
    int? RepsMax,
    int? DuracionSeg,
    int? DuracionMin,
    int DescansoSeg,
    decimal? PesoSugeridoKg,
    string Indicacion,
    string? Notas,
    IReadOnlyList<string> Imagenes);

public sealed record RutinaDelDiaDto(
    DateOnly Fecha,
    bool TienePlan,
    TipoDia TipoDia,
    int Semana,
    FasePlan? Fase,
    RutinaRefDto? Rutina,
    IReadOnlyList<EjercicioDelDiaDto> Ejercicios,
    Guid? SesionId,
    EstadoSesion? EstadoSesion);

public sealed class ServicioRutinaDelDia(IFormioDbContext db, IAlmacenObjetos almacen)
{
    public async Task<DiaPlan?> DiaAsync(DateOnly fecha, CancellationToken ct)
    {
        var perfil = await db.PerfilAsync(ct);
        var plan = await db.PlanesEntrenamiento.AsNoTracking()
            .Where(p => p.Activo).OrderByDescending(p => p.FechaCreacion).FirstOrDefaultAsync(ct);
        if (perfil is null || plan is null)
        {
            return null;
        }

        return CalendarioPlan.Resolver(fecha, plan.FechaInicio, perfil.DiasGym, perfil.DiaCardio);
    }

    public async Task<bool> EsDiaDeEntrenamientoAsync(DateOnly fecha, CancellationToken ct)
    {
        var dia = await DiaAsync(fecha, ct);
        if (dia is not null)
        {
            return dia.Tipo != TipoDia.Descanso;
        }

        var perfil = await db.PerfilAsync(ct);
        return perfil is not null && perfil.DiasGym.Contains(fecha.DayOfWeek);
    }

    public async Task<RutinaDelDiaDto> ResolverAsync(DateOnly fecha, CancellationToken ct, string? codigoForzado = null)
    {
        var perfil = await db.PerfilAsync(ct);
        var plan = await db.PlanActivoAsync(ct);
        var sesion = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => s.Fecha == fecha && s.Estado != EstadoSesion.Cancelada)
            .OrderByDescending(s => s.FechaHoraInicio)
            .Select(s => new { s.Id, s.Estado, s.CodigoRutina })
            .FirstOrDefaultAsync(ct);

        if (perfil is null || plan is null)
        {
            return new RutinaDelDiaDto(fecha, false, TipoDia.Descanso, 0, null, null, [], sesion?.Id, sesion?.Estado);
        }

        var dia = CalendarioPlan.Resolver(fecha, plan.FechaInicio, perfil.DiasGym, perfil.DiaCardio);
        var codigo = codigoForzado ?? sesion?.CodigoRutina ?? dia.CodigoRutina;
        var rutina = codigo is null ? null : plan.Rutina(codigo);
        if (rutina is null || dia.Semana == 0)
        {
            return new RutinaDelDiaDto(fecha, true, TipoDia.Descanso, dia.Semana, null, null, [], sesion?.Id, sesion?.Estado);
        }

        var tipoDia = rutina.Codigo == PlantillaPlanPrincipiante.CodigoCardio ? TipoDia.Cardio : TipoDia.Fuerza;
        var ejercicios = rutina.Ejercicios.OrderBy(e => e.Orden).ToList();
        var imagenes = await ImagenesAsync(ejercicios.Where(e => e.EjercicioId is not null).Select(e => e.EjercicioId!.Value), ct);

        var detalle = new List<EjercicioDelDiaDto>();
        foreach (var ejercicio in ejercicios)
        {
            var prescripcion = ejercicio.Prescribir(dia.Semana);
            decimal? sugerido = null;
            if (ejercicio.Tipo == TipoEjercicioPlan.Fuerza)
            {
                var anteriores = await UltimaSesionAsync(ejercicio.Clave, fecha, ct);
                sugerido = CalculadoraCarga.Sugerir(prescripcion, anteriores, ejercicio.IncrementoKg);
            }

            detalle.Add(new EjercicioDelDiaDto(
                ejercicio.Id, ejercicio.Clave, ejercicio.Nombre, ejercicio.EjercicioId, ejercicio.Tipo,
                prescripcion.Series, prescripcion.RepsMin, prescripcion.RepsMax, prescripcion.DuracionSeg,
                prescripcion.DuracionMin, prescripcion.DescansoSeg, sugerido, prescripcion.Indicacion, ejercicio.Notas,
                ejercicio.EjercicioId is { } id && imagenes.TryGetValue(id, out var urls) ? urls : []));
        }

        return new RutinaDelDiaDto(
            fecha, true, tipoDia, dia.Semana, ProgresionPlan.Fase(dia.Semana),
            new RutinaRefDto(rutina.Id, rutina.Codigo, rutina.Nombre), detalle, sesion?.Id, sesion?.Estado);
    }

    private async Task<IReadOnlyList<SerieAnterior>> UltimaSesionAsync(string clave, DateOnly antesDe, CancellationToken ct)
    {
        var sesionId = await db.SeriesEntrenamiento.AsNoTracking()
            .Where(s => s.Clave == clave)
            .Join(
                db.SesionesEntrenamiento.AsNoTracking().Where(s => s.Estado == EstadoSesion.Completada && s.Fecha < antesDe),
                serie => serie.SesionId,
                sesion => sesion.Id,
                (serie, sesion) => new { sesion.Id, sesion.FechaHoraInicio })
            .OrderByDescending(x => x.FechaHoraInicio)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);

        if (sesionId is null)
        {
            return [];
        }

        return await db.SeriesEntrenamiento.AsNoTracking()
            .Where(s => s.SesionId == sesionId && s.Clave == clave)
            .OrderBy(s => s.NumeroSerie)
            .Select(s => new SerieAnterior(s.PesoKg, s.Reps))
            .ToListAsync(ct);
    }

    /// <summary>URLs públicas (<c>/media/...</c>) de las 2 imágenes de cada ejercicio del catálogo.</summary>
    internal async Task<Dictionary<Guid, IReadOnlyList<string>>> ImagenesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        var filas = await db.Ejercicios.AsNoTracking()
            .Where(e => lista.Contains(e.Id))
            .Select(e => new { e.Id, e.Imagen1Key, e.Imagen2Key })
            .ToListAsync(ct);

        return filas.ToDictionary(
            f => f.Id,
            f => (IReadOnlyList<string>)new[] { almacen.UrlPublica(f.Imagen1Key), almacen.UrlPublica(f.Imagen2Key) }
                .Where(u => u is not null).Select(u => u!).ToList());
    }
}
