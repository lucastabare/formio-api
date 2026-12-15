using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Formio.Api.Modelos;
using Formio.Domain.Comunes;

namespace Formio.Api.Middlewares;

public sealed class ApiKeyMiddleware(RequestDelegate siguiente, string apiKey)
{
    public const string Header = "X-Api-Key";

    private static readonly string[] RutasLibres = ["/health", "/health/ready"];

    private readonly byte[] _esperada = Encoding.UTF8.GetBytes(apiKey);

    public async Task InvokeAsync(HttpContext contexto)
    {
        if (EsLibre(contexto.Request.Path) || EsValida(contexto.Request.Headers[Header].ToString()))
        {
            await siguiente(contexto);
            return;
        }

        await EscritorErrores.EscribirAsync(contexto, StatusCodes.Status401Unauthorized, CodigosError.ApiKeyInvalida,
            $"Falta el header {Header} o no es válido.");
    }

    public static bool EsLibre(PathString ruta) =>
        RutasLibres.Any(r => string.Equals(ruta.Value?.TrimEnd('/'), r, StringComparison.OrdinalIgnoreCase));

    private bool EsValida(string recibida)
    {
        if (string.IsNullOrEmpty(recibida))
        {
            return false;
        }

        var bytes = Encoding.UTF8.GetBytes(recibida);
        return CryptographicOperations.FixedTimeEquals(bytes, _esperada);
    }
}

public static class EscritorErrores
{
    public static async Task EscribirAsync(HttpContext contexto, int estado, string codigo, string mensaje)
    {
        if (contexto.Response.HasStarted)
        {
            return;
        }

        contexto.Response.StatusCode = estado;
        contexto.Response.ContentType = "application/json; charset=utf-8";
        var opciones = contexto.RequestServices?.GetService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()?.Value.JsonSerializerOptions
            ?? new JsonSerializerOptions(JsonSerializerDefaults.Web);
        await JsonSerializer.SerializeAsync(
            contexto.Response.Body,
            ApiResponse.Fallida(new ApiError(codigo, mensaje, []), contexto.TraceIdentifier),
            opciones);
    }
}
