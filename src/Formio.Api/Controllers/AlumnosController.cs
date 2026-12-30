using Formio.Api.Configuracion;
using Formio.Api.Modelos;
using Formio.Application.Funcionalidades.Asignacion;
using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Cinta;
using Formio.Application.Funcionalidades.Comidas;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Logros;
using Formio.Application.Funcionalidades.Mediciones;
using Formio.Application.Funcionalidades.Seguimiento;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

/// <summary>
/// Seguimiento de un alumno por su profe o el admin. Las lecturas de datos del alumno son las mismas consultas de la
/// app, ejecutadas como el alumno (<see cref="EjecutorComoAlumno"/>); 404 si el alumno no es visible.
/// </summary>
[Route("api/alumnos/{alumnoId:guid}")]
[Authorize(Policy = Politicas.AdminOProfe)]
public sealed class AlumnosController(ISender mediador, EjecutorComoAlumno ejecutor) : FormioBaseController(mediador)
{
    [HttpGet("ficha")]
    public Task<IActionResult> Ficha(Guid alumnoId, CancellationToken ct) => Enviar(new FichaAlumnoConsulta(alumnoId), ct);

    [HttpGet("pesos/progreso")]
    public Task<IActionResult> ProgresoPeso(Guid alumnoId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ObtenerProgresoPesoConsulta(desde, hasta), ct);

    [HttpGet("pesos")]
    public Task<IActionResult> Pesos(Guid alumnoId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ObtenerHistorialPesosConsulta(desde, hasta), ct);

    [HttpGet("mediciones")]
    public Task<IActionResult> Mediciones(Guid alumnoId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ListarMedicionesConsulta(desde, hasta), ct);

    [HttpGet("comidas/historial")]
    public Task<IActionResult> HistorialCalorias(Guid alumnoId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        ComoAlumno(alumnoId, new HistorialCaloriasConsulta(desde, hasta), ct);

    [HttpGet("comidas")]
    public Task<IActionResult> Comidas(Guid alumnoId, [FromQuery] DateOnly? fecha, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ListarComidasConsulta(fecha), ct);

    [HttpGet("comidas/resumen")]
    public Task<IActionResult> ResumenComidas(Guid alumnoId, [FromQuery] DateOnly? fecha, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ResumenDiaConsulta(fecha), ct);

    [HttpGet("entrenamientos")]
    public Task<IActionResult> Entrenamientos(Guid alumnoId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ListarSesionesConsulta(desde, hasta), ct);

    [HttpGet("entrenamientos/{sesionId:guid}")]
    public Task<IActionResult> Entrenamiento(Guid alumnoId, Guid sesionId, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ObtenerSesionConsulta(sesionId), ct);

    [HttpGet("ejercicios/{ejercicioId:guid}/historial")]
    public Task<IActionResult> HistorialEjercicio(Guid alumnoId, Guid ejercicioId, CancellationToken ct) =>
        ComoAlumno(alumnoId, new HistorialEjercicioConsulta(ejercicioId), ct);

    [HttpGet("cinta/historial")]
    public Task<IActionResult> Cinta(Guid alumnoId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        ComoAlumno(alumnoId, new ObtenerHistorialCintaConsulta(desde, hasta), ct);

    [HttpGet("logros")]
    public Task<IActionResult> Logros(Guid alumnoId, CancellationToken ct) => ComoAlumno(alumnoId, new ListarLogrosConsulta(), ct);

    // ---------- Plan ----------

    [HttpGet("plan")]
    public Task<IActionResult> Plan(Guid alumnoId, CancellationToken ct) => Enviar(new ObtenerPlanAlumnoConsulta(alumnoId), ct);

    /// <summary>Edita el plan asignado del alumno (mismo árbol que una plantilla) sin tocar la plantilla.</summary>
    [HttpPut("plan")]
    public Task<IActionResult> ActualizarPlan(Guid alumnoId, PlanAlumnoCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new ActualizarPlanAlumnoComando(alumnoId, cuerpo.Nombre, cuerpo.FechaInicio, cuerpo.Semanas ?? []), ct);

    [HttpGet("planes")]
    public Task<IActionResult> Planes(Guid alumnoId, CancellationToken ct) => Enviar(new ListarPlanesAlumnoConsulta(alumnoId), ct);

    // ---------- Notas privadas ----------

    [HttpGet("notas")]
    public Task<IActionResult> Notas(Guid alumnoId, CancellationToken ct) => Enviar(new ListarNotasAlumnoConsulta(alumnoId), ct);

    [HttpPost("notas")]
    public Task<IActionResult> CrearNota(Guid alumnoId, NotaCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new CrearNotaAlumnoComando(alumnoId, cuerpo.Texto), ct, StatusCodes.Status201Created);

    [HttpPut("notas/{notaId:guid}")]
    public Task<IActionResult> EditarNota(Guid alumnoId, Guid notaId, NotaCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new EditarNotaAlumnoComando(alumnoId, notaId, cuerpo.Texto), ct);

    [HttpDelete("notas/{notaId:guid}")]
    public Task<IActionResult> EliminarNota(Guid alumnoId, Guid notaId, CancellationToken ct) =>
        Enviar(new EliminarNotaAlumnoComando(alumnoId, notaId), ct);

    private async Task<IActionResult> ComoAlumno<T>(Guid alumnoId, IRequest<Domain.Comunes.Result<T>> consulta, CancellationToken ct) =>
        Responder(await ejecutor.EnviarAsync(alumnoId, consulta, ct));
}
