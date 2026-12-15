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
    [EnableRateLimiting("login")]
    public Task<IActionResult> Login(LoginComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public Task<IActionResult> Refrescar(RefrescarComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpPost("logout")]
    public Task<IActionResult> Logout(LogoutComando comando, CancellationToken ct) => Enviar(comando, ct);
}
