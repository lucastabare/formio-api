using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Mediciones;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/mediciones")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class MedicionesController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost]
    public Task<IActionResult> Registrar(RegistrarMedicionComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        Enviar(new ListarMedicionesConsulta(desde, hasta), ct);

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Eliminar(Guid id, CancellationToken ct) => Enviar(new EliminarMedicionComando(id), ct);
}
