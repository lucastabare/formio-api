using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Cinta;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

/// <summary>Caminata en la cinta de casa durante las dailys.</summary>
[Route("api/cinta")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class CintaController(ISender mediador) : FormioBaseController(mediador)
{
    /// <summary>Objetivo del día según el plan y lo hecho hoy.</summary>
    [HttpGet("hoy")]
    public Task<IActionResult> Hoy(CancellationToken ct) => Enviar(new ObtenerCintaHoyConsulta(), ct);

    [HttpPost("sesiones")]
    public Task<IActionResult> Registrar(RegistrarSesionCintaComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpGet("historial")]
    public Task<IActionResult> Historial([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        Enviar(new ObtenerHistorialCintaConsulta(desde, hasta), ct);
}
