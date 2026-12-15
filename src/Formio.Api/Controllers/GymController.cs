using Formio.Application.Funcionalidades.Plan;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/gym")]
public sealed class GymController(ISender mediador) : FormioBaseController(mediador)
{
    /// <summary>Los 7 días (lunes a domingo) de la semana de <c>fecha</c> en una sola llamada.</summary>
    [HttpGet("plan-semanal")]
    public Task<IActionResult> PlanSemanal([FromQuery] DateOnly? fecha, CancellationToken ct) =>
        Enviar(new ObtenerPlanSemanalConsulta(fecha), ct);
}
