using System.Security.Claims;
using System.Threading.RateLimiting;
using Formio.Api.Middlewares;
using Formio.Domain.Comunes;
using Formio.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;

namespace Formio.Api.Configuracion;

public static class Politicas
{
    public const string SoloAdmin = "SoloAdmin";
    public const string AdminOProfe = "AdminOProfe";
    public const string Alumno = "Alumno";

    public const string RateLimitLogin = "login";
    public const int LoginsPorMinutoPorIp = 10;
}

/// <summary>
/// Autenticación JWT, policies por rol y rate limit del login. Separado de <c>Program</c> para que los tests de
/// autorización armen el mismo pipeline sobre un TestServer.
/// </summary>
public static class SeguridadApi
{
    public static IServiceCollection AgregarSeguridadApi(this IServiceCollection services, OpcionesJwt jwt)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = OpcionesJwt.Emisor,
                    ValidAudience = OpcionesJwt.Audiencia,
                    IssuerSigningKey = jwt.Clave(),
                    ValidateIssuerSigningKey = true,
                    RoleClaimType = ClaimsFormio.Rol,
                    NameClaimType = "sub",
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                o.Events = new JwtBearerEvents
                {
                    OnChallenge = async contexto =>
                    {
                        contexto.HandleResponse();
                        var expirado = contexto.AuthenticateFailure is SecurityTokenExpiredException;
                        await EscritorErrores.EscribirAsync(
                            contexto.HttpContext,
                            StatusCodes.Status401Unauthorized,
                            expirado ? CodigosError.TokenExpirado : CodigosError.NoAutenticado,
                            expirado ? "El token venció. Renovalo con /api/auth/refresh." : "Iniciá sesión para continuar.");
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Politicas.SoloAdmin, p => p.RequireAuthenticatedUser().RequireRole("admin"))
            .AddPolicy(Politicas.AdminOProfe, p => p.RequireAuthenticatedUser().RequireRole("admin", "profe"))
            .AddPolicy(Politicas.Alumno, p => p.RequireAuthenticatedUser().RequireRole("alumno"));
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ResultadoAutorizacion>();

        // La API solo escucha en 127.0.0.1:5090 (nginx) y en la red de Docker (formio-web): el que llega es siempre un proxy
        // propio. Sin esto, RemoteIpAddress es el gateway de Docker o el contenedor de la web, y el rate limit del login
        // "por IP" sería uno solo para todos. ForwardLimit 1: vale la última IP de X-Forwarded-For, la que puso el proxy.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            foreach (var red in RedesDeProxies)
            {
                o.KnownIPNetworks.Add(red);
            }
        });

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(Politicas.RateLimitLogin, contexto => RateLimitPartition.GetFixedWindowLimiter(
                contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Politicas.LoginsPorMinutoPorIp, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
                }));
            o.OnRejected = (contexto, _) => new ValueTask(EscritorErrores.EscribirAsync(
                contexto.HttpContext, StatusCodes.Status429TooManyRequests, CodigosError.DemasiadosIntentos,
                "Demasiados intentos. Esperá un minuto."));
        });

        return services;
    }

    /// <summary>Redes desde las que se acepta X-Forwarded-For: loopback y las privadas (Docker).</summary>
    public static readonly IReadOnlyList<System.Net.IPNetwork> RedesDeProxies =
    [
        System.Net.IPNetwork.Parse("127.0.0.0/8"),
        System.Net.IPNetwork.Parse("::1/128"),
        System.Net.IPNetwork.Parse("10.0.0.0/8"),
        System.Net.IPNetwork.Parse("172.16.0.0/12"),
        System.Net.IPNetwork.Parse("192.168.0.0/16"),
    ];

    /// <summary>IP real detrás del proxy, rate limit, autenticación, estado del usuario (activo, contraseña temporal, roles vigentes) y autorización.</summary>
    public static IApplicationBuilder UsarSeguridadApi(this IApplicationBuilder app) => app
        .UseForwardedHeaders()
        .UseRateLimiter()
        .UseAuthentication()
        .UseMiddleware<EstadoUsuarioMiddleware>()
        .UseAuthorization();
}

/// <summary>Un 403 de policy responde con el envelope de la API (<c>SIN_PERMISO</c>) en vez de un cuerpo vacío.</summary>
public sealed class ResultadoAutorizacion : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _porDefecto = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            return EscritorErrores.EscribirAsync(context, StatusCodes.Status403Forbidden, CodigosError.SinPermiso,
                "No tenés permiso para esta acción.");
        }

        return _porDefecto.HandleAsync(next, context, policy, authorizeResult);
    }
}

public static class ExtensionesClaims
{
    public static Guid? UsuarioId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;
}
