using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Alimentos;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/alimentos")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class AlimentosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Buscar([FromQuery] string? buscar, [FromQuery] string? categoria, CancellationToken ct, [FromQuery] int limite = 50) =>
        Enviar(new BuscarAlimentosConsulta(buscar, categoria, limite), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct) => Enviar(new ObtenerAlimentoConsulta(id), ct);

    [HttpPost]
    public Task<IActionResult> Crear(CrearAlimentoComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);
}
