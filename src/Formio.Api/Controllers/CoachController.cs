using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Coach;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/coach")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class CoachController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost("mensaje")]
    public Task<IActionResult> Mensaje(EnviarMensajeCoachComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpGet("conversaciones")]
    public Task<IActionResult> Conversaciones(CancellationToken ct) => Enviar(new ListarConversacionesConsulta(), ct);

    [HttpGet("conversaciones/{id:guid}")]
    public Task<IActionResult> Conversacion(Guid id, CancellationToken ct) => Enviar(new ObtenerConversacionConsulta(id), ct);
}
