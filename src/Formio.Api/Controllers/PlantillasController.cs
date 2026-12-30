using Formio.Api.Configuracion;
using Formio.Api.Modelos;
using Formio.Application.Funcionalidades.Asignacion;
using Formio.Application.Funcionalidades.Plantillas;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

/// <summary>Plantillas por semanas (profe: propias + globales; admin: todas).</summary>
[Route("api/plantillas")]
[Authorize(Policy = Politicas.AdminOProfe)]
public sealed class PlantillasController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Listar(
        [FromQuery] string? buscar,
        [FromQuery] ObjetivoPlantilla? objetivo,
        [FromQuery] NivelPlantilla? nivel,
        [FromQuery] string? alcance,
        CancellationToken ct,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanio = 50) =>
        Enviar(new ListarPlantillasConsulta(buscar, objetivo, nivel, alcance, pagina, tamanio), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct) => Enviar(new ObtenerPlantillaConsulta(id), ct);

    [HttpPost]
    public Task<IActionResult> Crear(PlantillaCuerpo c, CancellationToken ct) =>
        Enviar(new CrearPlantillaComando(c.Nombre, c.Descripcion, c.Objetivo, c.Nivel, c.Global, c.PropietarioId, c.Semanas ?? []), ct,
            StatusCodes.Status201Created);

    /// <summary>Guardado atómico: datos y árbol completo.</summary>
    [HttpPut("{id:guid}")]
    public Task<IActionResult> Actualizar(Guid id, PlantillaCuerpo c, CancellationToken ct) =>
        Enviar(new ActualizarPlantillaComando(id, c.Nombre, c.Descripcion, c.Objetivo, c.Nivel, c.Global, c.PropietarioId, c.Semanas ?? []), ct);

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Eliminar(Guid id, CancellationToken ct) => Enviar(new EliminarPlantillaComando(id), ct);

    [HttpPost("{id:guid}/duplicar")]
    public Task<IActionResult> Duplicar(Guid id, DuplicarPlantillaCuerpo? cuerpo, CancellationToken ct) =>
        Enviar(new DuplicarPlantillaComando(id, cuerpo?.Nombre), ct, StatusCodes.Status201Created);

    [HttpPost("{id:guid}/semanas/{numero:int}/duplicar")]
    public Task<IActionResult> DuplicarSemana(Guid id, int numero, DuplicarSemanaCuerpo? cuerpo, CancellationToken ct) =>
        Enviar(new DuplicarSemanaComando(id, numero, cuerpo?.DespuesDe), ct);

    [HttpPost("{id:guid}/rutinas/{rutinaId:guid}/duplicar")]
    public Task<IActionResult> DuplicarRutina(Guid id, Guid rutinaId, CancellationToken ct) =>
        Enviar(new DuplicarRutinaComando(id, rutinaId), ct);

    /// <summary>Copia la plantilla al plan de cada alumno (cierra el plan activo de cada uno).</summary>
    [HttpPost("{id:guid}/asignar")]
    public Task<IActionResult> Asignar(Guid id, AsignarPlantillaCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new AsignarPlantillaComando(id, cuerpo.AlumnoIds ?? [], cuerpo.FechaInicio), ct);
}
