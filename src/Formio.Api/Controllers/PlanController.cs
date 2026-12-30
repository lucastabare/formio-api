using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Plan;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/plan")]
[Authorize(Policy = Politicas.Alumno)]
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

[Route("api/admin/plan")]
[Authorize(Policy = Politicas.SoloAdmin)]
public sealed class AdminPlanController(ISender mediador) : FormioBaseController(mediador)
{
    /// <summary>
    /// Vincula los ejercicios de los planes ya generados con el catálogo importado (tabla de equivalencias del
    /// generador) y completa el ejercicio de las series ya registradas. Idempotente; no borra sesiones ni historial.
    /// </summary>
    [HttpPost("vincular-catalogo")]
    public Task<IActionResult> VincularCatalogo(CancellationToken ct) => Enviar(new VincularPlanConCatalogoComando(), ct);
}
