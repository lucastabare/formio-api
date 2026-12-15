using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Application.Funcionalidades.Entrenamientos;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/ejercicios")]
public sealed class EjerciciosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Buscar(
        [FromQuery] string? buscar,
        [FromQuery] string? grupoMuscular,
        [FromQuery] string? equipamiento,
        CancellationToken ct,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanio = 30) =>
        Enviar(new BuscarEjerciciosConsulta(buscar, grupoMuscular, equipamiento, pagina, tamanio), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct) => Enviar(new ObtenerEjercicioConsulta(id), ct);

    [HttpGet("{id:guid}/historial")]
    public Task<IActionResult> Historial(Guid id, CancellationToken ct) => Enviar(new HistorialEjercicioConsulta(id), ct);
}

[Route("api/admin/ejercicios")]
public sealed class AdminEjerciciosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost("importar")]
    public Task<IActionResult> Importar(CancellationToken ct) =>
        Enviar(new EncolarImportacionEjerciciosComando(), ct, StatusCodes.Status202Accepted);
}
