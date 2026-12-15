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

public sealed record EjercicioPlanDto(
    Guid Id, string Clave, string Nombre, Guid? EjercicioId, TipoEjercicioPlan Tipo, int Orden,
    decimal IncrementoKg, int? DuracionMinBase, bool EsCalentamiento, string? Notas);

public sealed record RutinaPlanDto(Guid Id, string Codigo, string Nombre, IReadOnlyList<EjercicioPlanDto> Ejercicios);

public sealed record PlanDto(
    Guid Id, DateOnly FechaInicio, string Descripcion, int SemanaActual, FasePlan Fase,
    IReadOnlyList<DiaSemana> DiasGym, DiaSemana? DiaCardio, int SemanaInicioCardio, IReadOnlyList<RutinaPlanDto> Rutinas);

internal static class MapeoPlan
{
    public static PlanDto ADto(PlanEntrenamiento plan, Domain.Entidades.Perfil perfil, DateOnly hoy)
    {
        var semana = Math.Max(ProgresionPlan.Semana(plan.FechaInicio, hoy), 1);
        return new PlanDto(
            plan.Id, plan.FechaInicio, plan.Descripcion, semana, ProgresionPlan.Fase(semana),
            perfil.DiasGym.Select(d => d.ADiaSemana()).ToList(), perfil.DiaCardio?.ADiaSemana(),
            PlantillaPlanPrincipiante.SemanaInicioCardio,
            plan.Rutinas.OrderBy(r => r.Orden).Select(r => new RutinaPlanDto(
                r.Id, r.Codigo, r.Nombre,
                r.Ejercicios.OrderBy(e => e.Orden).Select(e => new EjercicioPlanDto(
                    e.Id, e.Clave, e.Nombre, e.EjercicioId, e.Tipo, e.Orden, e.IncrementoKg,
                    e.DuracionMinBase, e.EsCalentamiento, e.Notas)).ToList())).ToList());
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

public sealed class GenerarPlanHandler(IFormioDbContext db, IReloj reloj) : IRequestHandler<GenerarPlanComando, Result<PlanDto>>
{
    public const string FuentePlan = "free-exercise-db";

    public async Task<Result<PlanDto>> Handle(GenerarPlanComando request, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(cancellationToken);
        if (perfil is null)
        {
            return Error.NoEncontrado(CodigosError.PerfilNoEncontrado, "Todavía no hay perfil.");
        }

        var activos = await db.PlanesEntrenamiento.Where(p => p.Activo).ToListAsync(cancellationToken);
        activos.ForEach(p => p.Desactivar());

        var plantilla = PlantillaPlanPrincipiante.Rutinas;
        var candidatos = plantilla.SelectMany(r => r.Puestos).SelectMany(p => p.Candidatos).Distinct().ToList();
        var porId = await db.Ejercicios.AsNoTracking()
            .Where(e => e.Fuente == FuentePlan && candidatos.Contains(e.IdExterno))
            .Select(e => new { e.Id, e.IdExterno })
            .ToDictionaryAsync(e => e.IdExterno, e => e.Id, cancellationToken);

        var resueltos = new Dictionary<string, Guid?>();
        foreach (var puesto in plantilla.SelectMany(r => r.Puestos))
        {
            resueltos[puesto.Clave] = await ResolverAsync(puesto, porId, cancellationToken);
        }

        var plan = PlanEntrenamiento.Generar(request.FechaInicio ?? reloj.Hoy, plantilla, p => resueltos[p.Clave], reloj.Ahora);
        db.PlanesEntrenamiento.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
        return MapeoPlan.ADto(plan, perfil, reloj.Hoy);
    }

    private async Task<Guid?> ResolverAsync(PuestoPlantilla puesto, Dictionary<string, Guid> porId, CancellationToken ct)
    {
        foreach (var candidato in puesto.Candidatos)
        {
            if (porId.TryGetValue(candidato, out var id))
            {
                return id;
            }
        }

        foreach (var termino in puesto.TerminosBusqueda)
        {
            var encontrado = await db.Ejercicios.AsNoTracking()
                .Where(e => e.Nombre.ToLower().Contains(termino))
                .OrderBy(e => e.Nombre.Length)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(ct);
            if (encontrado is not null)
            {
                return encontrado;
            }
        }

        return null;
    }
}

public sealed record ObtenerPlanConsulta : IRequest<Result<PlanDto>>;

public sealed class ObtenerPlanHandler(IFormioDbContext db, IReloj reloj) : IRequestHandler<ObtenerPlanConsulta, Result<PlanDto>>
{
    public async Task<Result<PlanDto>> Handle(ObtenerPlanConsulta request, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(cancellationToken);
        var plan = await db.PlanActivoAsync(cancellationToken);
        if (perfil is null || plan is null)
        {
            return Error.NoEncontrado(CodigosError.PlanNoEncontrado, "Todavía no hay un plan. Generalo con POST /api/plan/generar.");
        }

        return MapeoPlan.ADto(plan, perfil, reloj.Hoy);
    }
}

public sealed record ObtenerRutinaDelDiaConsulta(DateOnly? Fecha) : IRequest<Result<RutinaDelDiaDto>>;

public sealed class ObtenerRutinaDelDiaHandler(ServicioRutinaDelDia servicio, IReloj reloj)
    : IRequestHandler<ObtenerRutinaDelDiaConsulta, Result<RutinaDelDiaDto>>
{
    public async Task<Result<RutinaDelDiaDto>> Handle(ObtenerRutinaDelDiaConsulta request, CancellationToken cancellationToken) =>
        await servicio.ResolverAsync(request.Fecha ?? reloj.Hoy, cancellationToken);
}
