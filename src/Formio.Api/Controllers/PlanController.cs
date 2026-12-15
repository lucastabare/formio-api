using Formio.Application.Funcionalidades.Plan;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/plan")]
public sealed class PlanController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost("generar")]
    public Task<IActionResult> Generar(GenerarPlanComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpGet]
    public Task<IActionResult> Obtener(CancellationToken ct) => Enviar(new ObtenerPlanConsulta(), ct);

    [HttpGet("rutina-del-dia")]
    public Task<IActionResult> RutinaDelDia([FromQuery] DateOnly? fecha, CancellationToken ct) =>
        Enviar(new ObtenerRutinaDelDiaConsulta(fecha), ct);
}
