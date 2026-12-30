using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Auth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Formio.Api.Controllers;

[Route("api/auth")]
public sealed class AuthController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(Politicas.RateLimitLogin)]
    public Task<IActionResult> Login(LoginComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(Politicas.RateLimitLogin)]
    public Task<IActionResult> Refrescar(RefrescarComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpPost("logout")]
    public Task<IActionResult> Logout(LogoutComando comando, CancellationToken ct) => Enviar(comando, ct);

    /// <summary>Cambia la contraseña (también la temporal). Revoca las demás sesiones y devuelve tokens nuevos.</summary>
    [HttpPost("cambiar-password")]
    public Task<IActionResult> CambiarPassword(CambiarPasswordComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpGet("yo")]
    public Task<IActionResult> Yo(CancellationToken ct) => Enviar(new ObtenerYoConsulta(), ct);

    [HttpPut("yo")]
    public Task<IActionResult> ActualizarYo(ActualizarYoComando comando, CancellationToken ct) => Enviar(comando, ct);
}
