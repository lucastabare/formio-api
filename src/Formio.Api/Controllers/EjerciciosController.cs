using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Api.Modelos;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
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
        [FromQuery] OrigenEjercicio? origen,
        CancellationToken ct,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanio = 30) =>
        Enviar(new BuscarEjerciciosConsulta(buscar, grupoMuscular, equipamiento, pagina, tamanio, origen), ct);

    [HttpGet("filtros")]
    public Task<IActionResult> Filtros(CancellationToken ct) => Enviar(new FiltrosEjerciciosConsulta(), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct) => Enviar(new ObtenerEjercicioConsulta(id), ct);

    /// <summary>Admin: ejercicio global. Profe: propio (lo ven él y sus alumnos).</summary>
    [HttpPost]
    [Authorize(Policy = Politicas.AdminOProfe)]
    public Task<IActionResult> Crear(CrearEjercicioComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Politicas.AdminOProfe)]
    public Task<IActionResult> Editar(Guid id, EjercicioCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new EditarEjercicioComando(id, cuerpo.Nombre, cuerpo.GrupoMuscular, cuerpo.MusculosSecundarios, cuerpo.Equipamiento,
            cuerpo.Instrucciones), ct);

    /// <summary>Imagen 1 o 2 (multipart, campo <c>archivo</c>): jpg, png o webp de hasta 2 MB.</summary>
    [HttpPost("{id:guid}/imagenes/{numero:int}")]
    [Authorize(Policy = Politicas.AdminOProfe)]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 3 * 1024 * 1024)]
    public async Task<IActionResult> SubirImagen(Guid id, int numero, IFormFile archivo, CancellationToken ct)
    {
        await using var contenido = archivo.OpenReadStream();
        return await Enviar(new SubirImagenEjercicioComando(id, numero, contenido, archivo.Length), ct);
    }

    [HttpDelete("{id:guid}/imagenes/{numero:int}")]
    [Authorize(Policy = Politicas.AdminOProfe)]
    public Task<IActionResult> QuitarImagen(Guid id, int numero, CancellationToken ct) =>
        Enviar(new QuitarImagenEjercicioComando(id, numero), ct);

    [HttpGet("{id:guid}/historial")]
    [Authorize(Policy = Politicas.Alumno)]
    public Task<IActionResult> Historial(Guid id, CancellationToken ct) => Enviar(new HistorialEjercicioConsulta(id), ct);
}

[Route("api/admin/ejercicios")]
[Authorize(Policy = Politicas.SoloAdmin)]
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
