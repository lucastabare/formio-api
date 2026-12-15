using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Funcionalidades.Plan;

/// <summary>Semana de lunes a domingo; cada día con la misma forma que la rutina del día.</summary>
public sealed record PlanSemanalDto(DateOnly Desde, DateOnly Hasta, bool TienePlan, IReadOnlyList<RutinaDelDiaDto> Dias);

/// <summary>La semana (lunes a domingo) que contiene <c>Fecha</c>; por defecto, la de hoy.</summary>
public sealed record ObtenerPlanSemanalConsulta(DateOnly? Fecha) : IRequest<Result<PlanSemanalDto>>;

public sealed class ObtenerPlanSemanalHandler(ServicioRutinaDelDia servicio, IReloj reloj)
    : IRequestHandler<ObtenerPlanSemanalConsulta, Result<PlanSemanalDto>>
{
    public async Task<Result<PlanSemanalDto>> Handle(ObtenerPlanSemanalConsulta request, CancellationToken cancellationToken)
    {
        var lunes = Lunes(request.Fecha ?? reloj.Hoy);
        var dias = new List<RutinaDelDiaDto>(7);
        for (var i = 0; i < 7; i++)
        {
            // Secuencial: comparten el DbContext del scope.
            dias.Add(await servicio.ResolverAsync(lunes.AddDays(i), cancellationToken));
        }

        return new PlanSemanalDto(lunes, lunes.AddDays(6), dias.Exists(d => d.TienePlan), dias);
    }

    public static DateOnly Lunes(DateOnly fecha) => fecha.AddDays(-(((int)fecha.DayOfWeek + 6) % 7));
}
