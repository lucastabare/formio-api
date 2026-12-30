using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Logros;
using Formio.Application.Funcionalidades.Notificaciones;
using Formio.Application.Funcionalidades.Recordatorios;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/notificaciones")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class NotificacionesController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Listar(CancellationToken ct, [FromQuery] bool soloNoLeidas = false, [FromQuery] int pagina = 1, [FromQuery] int tamanio = 20) =>
        Enviar(new ListarNotificacionesConsulta(soloNoLeidas, pagina, tamanio), ct);

    [HttpGet("no-leidas/cantidad")]
    public Task<IActionResult> CantidadNoLeidas(CancellationToken ct) => Enviar(new ContarNoLeidasConsulta(), ct);

    [HttpPost("{id:guid}/leida")]
    public Task<IActionResult> MarcarLeida(Guid id, CancellationToken ct) => Enviar(new MarcarNotificacionLeidaComando(id), ct);

    [HttpPost("leer-todas")]
    public Task<IActionResult> LeerTodas(CancellationToken ct) => Enviar(new MarcarTodasLeidasComando(), ct);
}

[Route("api/recordatorios")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class RecordatoriosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet("pendientes")]
    public Task<IActionResult> Pendientes(CancellationToken ct) => Enviar(new ObtenerRecordatoriosPendientesConsulta(), ct);

    [HttpPost("{id:guid}/entregado")]
    public Task<IActionResult> Entregado(Guid id, CancellationToken ct) => Enviar(new MarcarRecordatorioEntregadoComando(id), ct);
}

[Route("api/logros")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class LogrosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Listar(CancellationToken ct) => Enviar(new ListarLogrosConsulta(), ct);
}
