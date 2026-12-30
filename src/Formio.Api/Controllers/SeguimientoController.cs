using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Seguimiento;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/seguimiento")]
[Authorize(Policy = Politicas.AdminOProfe)]
public sealed class SeguimientoController(ISender mediador) : FormioBaseController(mediador)
{
    /// <summary>Profe: sus alumnos. Admin: todos, o los de <paramref name="profeId"/>.</summary>
    [HttpGet("dashboard")]
    public Task<IActionResult> Dashboard([FromQuery] Guid? profeId, CancellationToken ct) => Enviar(new DashboardSeguimientoConsulta(profeId), ct);
}
