using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Dashboard;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/dashboard")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class DashboardController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Obtener(CancellationToken ct) => Enviar(new ObtenerDashboardConsulta(), ct);
}
