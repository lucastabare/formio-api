using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Comidas;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/comidas")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class ComidasController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] DateOnly? fecha, CancellationToken ct) => Enviar(new ListarComidasConsulta(fecha), ct);

    [HttpPost]
    public Task<IActionResult> Crear(CrearComidaComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpPost("{id:guid}/items")]
    public Task<IActionResult> AgregarItem(Guid id, ItemInput item, CancellationToken ct) => Enviar(new AgregarItemComando(id, item), ct);

    [HttpDelete("{id:guid}/items/{itemId:guid}")]
    public Task<IActionResult> QuitarItem(Guid id, Guid itemId, CancellationToken ct) => Enviar(new QuitarItemComando(id, itemId), ct);

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Eliminar(Guid id, CancellationToken ct) => Enviar(new EliminarComidaComando(id), ct);

    [HttpPost("estimar")]
    public Task<IActionResult> Estimar(EstimarComidaComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpGet("historial")]
    public Task<IActionResult> Historial([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        Enviar(new HistorialCaloriasConsulta(desde, hasta), ct);

    [HttpGet("resumen")]
    public Task<IActionResult> Resumen([FromQuery] DateOnly? fecha, CancellationToken ct) => Enviar(new ResumenDiaConsulta(fecha), ct);
}
