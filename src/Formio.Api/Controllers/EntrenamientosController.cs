using Formio.Api.Configuracion;
using Formio.Api.Modelos;
using Formio.Application.Funcionalidades.Entrenamientos;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/entrenamientos")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class EntrenamientosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost]
    public Task<IActionResult> Iniciar(IniciarEntrenamientoComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, CancellationToken ct) =>
        Enviar(new ListarSesionesConsulta(desde, hasta), ct);

    [HttpGet("racha")]
    public Task<IActionResult> Racha(CancellationToken ct) => Enviar(new ObtenerRachaConsulta(), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct) => Enviar(new ObtenerSesionConsulta(id), ct);

    [HttpPost("{id:guid}/series")]
    public Task<IActionResult> RegistrarSerie(Guid id, RegistrarSerieCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new RegistrarSerieComando(id, cuerpo.RutinaEjercicioId, cuerpo.PesoKg, cuerpo.Reps, cuerpo.DuracionSeg), ct);

    [HttpPost("{id:guid}/finalizar")]
    public Task<IActionResult> Finalizar(Guid id, FinalizarEntrenamientoCuerpo? cuerpo, CancellationToken ct) =>
        Enviar(new FinalizarEntrenamientoComando(id, cuerpo?.Nota), ct);
}
