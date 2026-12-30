using Formio.Api.Configuracion;
using Formio.Api.Modelos;
using Formio.Application.Funcionalidades.Balanza;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/pesos")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class PesosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost]
    public Task<IActionResult> Registrar(RegistrarPesoComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpGet]
    public Task<IActionResult> Historial([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        Enviar(new ObtenerHistorialPesosConsulta(desde, hasta), ct);

    /// <summary>Serie diaria, peso inicial, ritmo real de las últimas 4 semanas y fecha estimada al objetivo.</summary>
    [HttpGet("progreso")]
    public Task<IActionResult> Progreso([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        Enviar(new ObtenerProgresoPesoConsulta(desde, hasta), ct);

    /// <summary>Edita un pesaje.</summary>
    [HttpPut("{id:guid}")]
    public Task<IActionResult> Modificar(Guid id, ModificarPesoCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new ModificarPesoComando(id, cuerpo.FechaHora, cuerpo.PesoKg, cuerpo.Nota), ct);

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Eliminar(Guid id, CancellationToken ct) => Enviar(new EliminarPesoComando(id), ct);
}
