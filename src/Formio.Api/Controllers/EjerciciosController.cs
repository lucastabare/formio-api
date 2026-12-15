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
    /// <summary>
    /// Encola la importación de free-exercise-db (Hangfire) y devuelve el id del job. Si ya hay una en curso devuelve
    /// esa (<c>yaEnCurso: true</c>); <c>?forzar=true</c> encola otra igual.
    /// </summary>
    [HttpPost("importar")]
    public Task<IActionResult> Importar([FromQuery] bool forzar, CancellationToken ct) =>
        Enviar(new EncolarImportacionEjerciciosComando(forzar), ct, StatusCodes.Status202Accepted);

    /// <summary>Estado y progreso de la última importación.</summary>
    [HttpGet("importar/ultima")]
    public Task<IActionResult> UltimaImportacion(CancellationToken ct) =>
        Enviar(new ObtenerImportacionEjerciciosConsulta(null), ct);

    /// <summary>Estado y progreso de una importación.</summary>
    [HttpGet("importar/{jobId}")]
    public Task<IActionResult> Importacion(string jobId, CancellationToken ct) =>
        Enviar(new ObtenerImportacionEjerciciosConsulta(jobId), ct);
}
