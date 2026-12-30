using System.Security.Claims;
using Formio.Api.Configuracion;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Infrastructure.Seguridad;

namespace Formio.Api.Middlewares;

/// <summary>
/// Después de autenticar: valida contra la base (con caché corta) que el usuario siga activo y si tiene que cambiar la
/// contraseña, reemplaza los roles del token por los vigentes y fija el usuario actual del scope.
/// </summary>
public sealed class EstadoUsuarioMiddleware(RequestDelegate siguiente)
{
    /// <summary>Lo único que puede hacer un usuario con contraseña temporal.</summary>
    private static readonly (string Metodo, string Ruta)[] PermitidasConTemporal =
    [
        ("POST", "/api/auth/cambiar-password"),
        ("GET", "/api/auth/yo"),
        ("POST", "/api/auth/logout")
    ];

    /// <summary>Login y refresh no dependen del token que venga (validan sus credenciales).</summary>
    private static readonly string[] Anonimas = ["/api/auth/login", "/api/auth/refresh"];

    public async Task InvokeAsync(HttpContext contexto, CacheEstadoUsuarios estados, IFormioDbContext db, ContextoUsuario actual)
    {
        var ruta = contexto.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
        if (contexto.User.Identity?.IsAuthenticated != true || Anonimas.Any(a => ruta.Equals(a, StringComparison.OrdinalIgnoreCase)))
        {
            await siguiente(contexto);
            return;
        }

        var id = contexto.User.UsuarioId();
        var estado = id is null ? null : await estados.ObtenerAsync(id.Value, db, contexto.RequestAborted);
        if (estado is null || !estado.Activo)
        {
            await EscritorErrores.EscribirAsync(contexto, StatusCodes.Status401Unauthorized, CodigosError.UsuarioDesactivado,
                "Tu usuario está desactivado. Hablá con tu profe.");
            return;
        }

        if (estado.DebeCambiarPassword && !PermitidasConTemporal.Any(p =>
                p.Metodo.Equals(contexto.Request.Method, StringComparison.OrdinalIgnoreCase)
                && p.Ruta.Equals(ruta, StringComparison.OrdinalIgnoreCase)))
        {
            await EscritorErrores.EscribirAsync(contexto, StatusCodes.Status403Forbidden, CodigosError.DebeCambiarPassword,
                "Tenés que cambiar la contraseña temporal antes de seguir.");
            return;
        }

        var claims = contexto.User.Claims
            .Where(c => c.Type != ClaimsFormio.Rol)
            .Concat(estado.Roles.Select(r => new Claim(ClaimsFormio.Rol, ClaimsFormio.NombreRol(r))));
        contexto.User = new ClaimsPrincipal(new ClaimsIdentity(
            claims, contexto.User.Identity.AuthenticationType, "sub", ClaimsFormio.Rol));
        actual.Establecer(estado.Id, estado.Roles);

        await siguiente(contexto);
    }
}
