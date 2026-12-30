using Formio.Api.Configuracion;
using Formio.Api.Modelos;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/usuarios")]
[Authorize(Policy = Politicas.AdminOProfe)]
public sealed class UsuariosController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Listar(
        [FromQuery] RolUsuario? rol,
        [FromQuery] string? estado,
        [FromQuery] Guid? profeId,
        [FromQuery] bool? conPlan,
        [FromQuery] string? buscar,
        [FromQuery] string? orden,
        [FromQuery] string? direccion,
        CancellationToken ct,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamanio = 25) =>
        Enviar(new ListarUsuariosConsulta(rol, estado, profeId, conPlan, buscar, pagina, tamanio, orden, direccion), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct) => Enviar(new ObtenerUsuarioConsulta(id), ct);

    [HttpPost("profes")]
    [Authorize(Policy = Politicas.SoloAdmin)]
    public Task<IActionResult> CrearProfe(CrearProfeComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpPost("alumnos")]
    public Task<IActionResult> CrearAlumno(CrearAlumnoComando comando, CancellationToken ct) =>
        Enviar(comando, ct, StatusCodes.Status201Created);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Actualizar(Guid id, ActualizarUsuarioCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new ActualizarUsuarioComando(id, cuerpo.Nombre, cuerpo.Apellido, cuerpo.Email, cuerpo.Telefono), ct);

    [HttpPost("{id:guid}/desactivar")]
    public Task<IActionResult> Desactivar(Guid id, CancellationToken ct) => Enviar(new CambiarEstadoUsuarioComando(id, false), ct);

    [HttpPost("{id:guid}/activar")]
    public Task<IActionResult> Activar(Guid id, CancellationToken ct) => Enviar(new CambiarEstadoUsuarioComando(id, true), ct);

    [HttpPost("{id:guid}/resetear-password")]
    public Task<IActionResult> ResetearPassword(Guid id, CancellationToken ct) => Enviar(new ResetearPasswordComando(id), ct);

    [HttpPut("{id:guid}/profe")]
    [Authorize(Policy = Politicas.SoloAdmin)]
    public Task<IActionResult> ReasignarProfe(Guid id, ReasignarProfeCuerpo cuerpo, CancellationToken ct) =>
        Enviar(new ReasignarProfeComando(id, cuerpo.ProfeId), ct);
}
