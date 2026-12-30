using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Plan;

/// <summary>
/// Ejercicio del plan. Además de la definición del puesto trae, como <c>rutina-del-dia</c>, la prescripción de la
/// semana actual del plan (series, reps o duración, descanso, indicación) y las imágenes del ejercicio del catálogo.
/// </summary>
public sealed record EjercicioPlanDto(
    Guid Id, string Clave, string Nombre, Guid? EjercicioId, TipoEjercicioPlan Tipo, int Orden,
    decimal IncrementoKg, int? DuracionMinBase, bool EsCalentamiento, string? Notas,
    int Series, int? RepsMin, int? RepsMax, int? DuracionSeg, int? DuracionMin, int DescansoSeg, string Indicacion,
    IReadOnlyList<string> Imagenes);

/// <summary>Rutina del plan. <c>Semana</c> y <c>DiaSugerido</c> solo en planes asignados.</summary>
public sealed record RutinaPlanDto(
    Guid Id, string Codigo, string Nombre, IReadOnlyList<EjercicioPlanDto> Ejercicios, int? Semana = null, DiaSemana? DiaSugerido = null);

/// <summary>
/// Plan activo. En un plan asignado, <c>Rutinas</c> son las de la semana vigente (<c>SemanaActual</c>, que después
/// de la última semana se queda en la última) y <c>Fase</c> es null.
/// </summary>
public sealed record PlanDto(
    Guid Id, DateOnly FechaInicio, string Descripcion, int SemanaActual, FasePlan? Fase,
    IReadOnlyList<DiaSemana> DiasGym, DiaSemana? DiaCardio, int SemanaInicioCardio, IReadOnlyList<RutinaPlanDto> Rutinas,
    OrigenPlan Origen = OrigenPlan.Generado, string? Nombre = null, int? CantidadSemanas = null, bool Terminado = false);

internal static class MapeoPlan
{
    public static async Task<PlanDto> ADtoAsync(
        PlanEntrenamiento plan, Domain.Entidades.Perfil perfil, DateOnly hoy, ServicioRutinaDelDia rutinas, CancellationToken ct)
    {
        var semana = Math.Max(plan.SemanaVigente(hoy), 1);
        var visibles = plan.RutinasDeSemana(semana);
        var imagenes = await rutinas.ImagenesAsync(
            visibles.SelectMany(r => r.Ejercicios).Where(e => e.EjercicioId is not null).Select(e => e.EjercicioId!.Value), ct);
        return new PlanDto(
            plan.Id, plan.FechaInicio, plan.Descripcion, semana, plan.EsAsignado ? null : ProgresionPlan.Fase(semana),
            perfil.DiasGym.Select(d => d.ADiaSemana()).ToList(), perfil.DiaCardio?.ADiaSemana(),
            PlantillaPlanPrincipiante.SemanaInicioCardio,
            visibles.Select(r => new RutinaPlanDto(
                r.Id, r.Codigo, r.Nombre,
                r.Ejercicios.OrderBy(e => e.Orden).Select(e =>
                {
                    var p = e.Prescribir(semana);
                    return new EjercicioPlanDto(
                        e.Id, e.Clave, e.Nombre, e.EjercicioId, e.Tipo, e.Orden, e.IncrementoKg,
                        e.DuracionMinBase, e.EsCalentamiento, e.Notas,
                        p.Series, p.RepsMin, p.RepsMax, p.DuracionSeg, p.DuracionMin, p.DescansoSeg, p.Indicacion,
                        e.EjercicioId is { } id && imagenes.TryGetValue(id, out var urls) ? urls : []);
                }).ToList(), r.Semana, r.DiaSugerido?.ADiaSemana())).ToList(),
            plan.Origen, plan.NombreVisible, plan.CantidadSemanas, plan.EstaTerminado(hoy));
    }
}

public sealed record GenerarPlanComando(DateOnly? FechaInicio) : IRequest<Result<PlanDto>>;

public sealed class GenerarPlanValidador : AbstractValidator<GenerarPlanComando>
{
    public GenerarPlanValidador(IReloj reloj) =>
        RuleFor(x => x.FechaInicio)
            .Must(f => f is null || Math.Abs(f.Value.DayNumber - reloj.Hoy.DayNumber) <= 60)
            .WithMessage("La fecha de inicio tiene que estar dentro de los 60 días de hoy.");
}

public sealed class GenerarPlanHandler(IFormioDbContext db, ServicioRutinaDelDia rutinas, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<GenerarPlanComando, Result<PlanDto>>
{
    public const string FuentePlan = EquivalenciasCatalogoPlan.Fuente;

    public async Task<Result<PlanDto>> Handle(GenerarPlanComando request, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(usuario.Id, cancellationToken);
        if (perfil is null)
        {
            return Error.NoEncontrado(CodigosError.PerfilNoEncontrado, "Todavía no hay perfil.");
        }

        var activos = await db.PlanesEntrenamiento.Where(p => p.UsuarioId == usuario.Id && p.Activo).ToListAsync(cancellationToken);
        if (activos.Exists(p => p.EsAsignado))
        {
            return Error.Conflicto(CodigosError.PlanAsignado,
                "Tenés un plan asignado por tu profe: no se puede reemplazar por uno automático.");
        }

        activos.ForEach(p => p.Cerrar(reloj.Hoy));

        // Solo la tabla de equivalencias: si el catálogo todavía no está importado el puesto queda sin vincular y
        // POST /api/admin/plan/vincular-catalogo (o el final de la importación) lo vincula después.
        var catalogo = await CatalogoPlan.IdsAsync(db, cancellationToken);
        var plan = PlanEntrenamiento.Generar(
            request.FechaInicio ?? reloj.Hoy, PlantillaPlanPrincipiante.Rutinas, p => CatalogoPlan.Resolver(p.Clave, catalogo), reloj.Ahora);
        db.PlanesEntrenamiento.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
        return await MapeoPlan.ADtoAsync(plan, perfil, reloj.Hoy, rutinas, cancellationToken);
    }
}

/// <summary>Resolución de un puesto del plan a un ejercicio del catálogo según <see cref="EquivalenciasCatalogoPlan"/>.</summary>
internal static class CatalogoPlan
{
    /// <summary>IdExterno → Id de los ejercicios importados que usa la tabla de equivalencias.</summary>
    public static Task<Dictionary<string, Guid>> IdsAsync(IFormioDbContext db, CancellationToken ct)
    {
        var ids = EquivalenciasCatalogoPlan.IdsExternos;
        return db.Ejercicios.AsNoTracking()
            .Where(e => e.Fuente == EquivalenciasCatalogoPlan.Fuente && ids.Contains(e.IdExterno))
            .Select(e => new { e.Id, e.IdExterno })
            .ToDictionaryAsync(e => e.IdExterno, e => e.Id, StringComparer.Ordinal, ct);
    }

    public static Guid? Resolver(string clave, IReadOnlyDictionary<string, Guid> catalogo) =>
        EquivalenciasCatalogoPlan.De(clave)?.IdExterno is { } externo && catalogo.TryGetValue(externo, out var id) ? id : null;
}

public sealed record ObtenerPlanConsulta : IRequest<Result<PlanDto>>;

public sealed class ObtenerPlanHandler(IFormioDbContext db, ServicioRutinaDelDia rutinas, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ObtenerPlanConsulta, Result<PlanDto>>
{
    public async Task<Result<PlanDto>> Handle(ObtenerPlanConsulta request, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(usuario.Id, cancellationToken);
        var plan = await db.PlanActivoAsync(usuario.Id, cancellationToken);
        if (perfil is null || plan is null)
        {
            return Error.NoEncontrado(CodigosError.PlanNoEncontrado, "Todavía no hay un plan. Generalo con POST /api/plan/generar.");
        }

        return await MapeoPlan.ADtoAsync(plan, perfil, reloj.Hoy, rutinas, cancellationToken);
    }
}

public sealed record ObtenerRutinaDelDiaConsulta(DateOnly? Fecha) : IRequest<Result<RutinaDelDiaDto>>;

public sealed class ObtenerRutinaDelDiaHandler(ServicioRutinaDelDia servicio, IReloj reloj)
    : IRequestHandler<ObtenerRutinaDelDiaConsulta, Result<RutinaDelDiaDto>>
{
    public async Task<Result<RutinaDelDiaDto>> Handle(ObtenerRutinaDelDiaConsulta request, CancellationToken cancellationToken) =>
        await servicio.ResolverAsync(request.Fecha ?? reloj.Hoy, cancellationToken);
}
