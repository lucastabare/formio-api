using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Microsoft.Extensions.Logging;

namespace Formio.Infrastructure.Ia;

public sealed class OpcionesIa
{
    public string? Url { get; set; }

    public string? ApiKey { get; set; }

    public int TimeoutSeg { get; set; } = 60;

    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed class ClienteTallerYaIa(HttpClient http, OpcionesIa opciones, ILogger<ClienteTallerYaIa> logger, IUsuarioActual? usuario = null)
    : IClienteIa
{
    public const string HeaderToken = "X-Servicio-Token";
    public const string HeaderTrace = "X-Trace-Id";

    public const string HeaderUsuario = "X-Usuario-Id";
    public const string RutaCoach = "v1/formio/coach";
    public const string RutaEstimar = "v1/formio/comidas/estimar";
    public const string RutaTraducir = "v1/formio/traducir";

    public const string Idioma = "es-AR";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public bool EstaConfigurado => opciones.EstaConfigurado;

    public async Task<Result<RespuestaCoachIa>> ConversarAsync(SolicitudCoachIa solicitud, CancellationToken ct)
    {
        var respuesta = await EnviarAsync<RespuestaCoach>(RutaCoach, solicitud, ct);
        if (respuesta.EsFallido)
        {
            return respuesta.Error;
        }

        if (string.IsNullOrWhiteSpace(respuesta.Value.Respuesta))
        {
            return NoDisponible("La IA devolvió una respuesta vacía.");
        }

        return new RespuestaCoachIa(respuesta.Value.Respuesta.Trim(), LeerReceta(respuesta.Value.Receta));
    }

    /// <summary>
    /// La receta es opcional: si viene mal formada se descarta y la respuesta del coach se usa igual.
    /// </summary>
    internal RecetaIa? LeerReceta(JsonElement? receta)
    {
        if (receta is not { ValueKind: JsonValueKind.Object } elemento)
        {
            return null;
        }

        try
        {
            var cruda = elemento.Deserialize<RecetaCruda>(Json);
            if (cruda is null || string.IsNullOrWhiteSpace(cruda.Nombre))
            {
                return null;
            }

            var ingredientes = (cruda.Ingredientes ?? [])
                .Where(i => !string.IsNullOrWhiteSpace(i?.Nombre))
                .Select(i => new IngredienteIa(i!.Nombre!.Trim(), string.IsNullOrWhiteSpace(i.Cantidad) ? null : i.Cantidad.Trim()))
                .ToList();
            var pasos = (cruda.Pasos ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();
            return new RecetaIa(
                cruda.Nombre.Trim(),
                ingredientes,
                pasos,
                cruda.KcalAprox is { } kcal && kcal >= 0 ? (int)Math.Round(kcal) : null,
                cruda.ProteinaAprox is { } proteina && proteina >= 0 ? Math.Round(proteina, 1) : null);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "taller-ya-ia devolvió una receta que no cumple el contrato; se descarta");
            return null;
        }
    }

    public async Task<Result<IReadOnlyList<ItemEstimadoIa>>> EstimarComidaAsync(
        string texto, IReadOnlyList<AlimentoNoConsumidoIa> noConsumidos, CancellationToken ct)
    {
        var respuesta = await EnviarAsync<RespuestaEstimar>(RutaEstimar, new { texto, alimentosNoConsumidos = noConsumidos }, ct);
        if (respuesta.EsFallido)
        {
            return respuesta.Error;
        }

        var items = (respuesta.Value.Items ?? [])
            .Where(i => !string.IsNullOrWhiteSpace(i.Descripcion) && i.Gramos > 0)
            .Select(i => new ItemEstimadoIa(i.Descripcion!.Trim(), i.Gramos, Math.Max(i.Kcal, 0), Math.Max(i.ProteinaG, 0),
                Math.Max(i.CarbohidratosG, 0), Math.Max(i.GrasaG, 0)))
            .ToList();
        return items;
    }

    public const string LimiteMensual = "IA_LIMITE_MENSUAL";

    public async Task<TraduccionIa> TraducirAsync(IReadOnlyList<string> textos, CancellationToken ct)
    {
        if (!EstaConfigurado)
        {
            return TraduccionIa.Falla(EstadoTraduccionIa.Rechazado, "La IA no está configurada.");
        }

        try
        {
            using var mensaje = Pedido(RutaTraducir, new { textos, idioma = Idioma });
            using var respuesta = await http.SendAsync(mensaje, ct);
            if (respuesta.IsSuccessStatusCode)
            {
                var cuerpo = await respuesta.Content.ReadFromJsonAsync<RespuestaTraducir>(Json, ct);
                return cuerpo?.Traducciones is { } traducciones
                    ? TraduccionIa.Exito(traducciones)
                    : TraduccionIa.Falla(EstadoTraduccionIa.NoDisponible, "La IA devolvió una respuesta vacía.");
            }

            var codigo = await LeerErrorAsync(respuesta, ct);
            var estado = (int)respuesta.StatusCode;
            var detalle = $"{estado} {codigo}".Trim();
            return estado switch
            {
                429 when codigo == LimiteMensual => TraduccionIa.Falla(EstadoTraduccionIa.CupoMensualAgotado, detalle),
                429 => TraduccionIa.Falla(EstadoTraduccionIa.LimitePorMinuto, detalle, ReintentarEn(respuesta)),
                408 or >= 500 => TraduccionIa.Falla(EstadoTraduccionIa.NoDisponible, detalle),
                _ => TraduccionIa.Falla(EstadoTraduccionIa.Rechazado, detalle)
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "No se pudo llamar a taller-ya-ia en {Ruta}", RutaTraducir);
            return TraduccionIa.Falla(EstadoTraduccionIa.NoDisponible, ex.GetType().Name);
        }
    }

    /// <summary><c>Retry-After</c> en segundos o como fecha HTTP.</summary>
    private static TimeSpan? ReintentarEn(HttpResponseMessage respuesta)
    {
        var reintentar = respuesta.Headers.RetryAfter;
        if (reintentar?.Delta is { } delta)
        {
            return delta;
        }

        return reintentar?.Date is { } fecha ? fecha - DateTimeOffset.UtcNow : null;
    }

    private async Task<Result<T>> EnviarAsync<T>(string ruta, object cuerpo, CancellationToken ct) where T : class
    {
        if (!EstaConfigurado)
        {
            return NoDisponible("La IA no está configurada.");
        }

        try
        {
            using var mensaje = Pedido(ruta, cuerpo);
            using var respuesta = await http.SendAsync(mensaje, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                var detalle = await LeerErrorAsync(respuesta, ct);
                logger.LogWarning("taller-ya-ia respondió {Estado} {Codigo} en {Ruta}", (int)respuesta.StatusCode, detalle, ruta);
                return NoDisponible($"La IA respondió {(int)respuesta.StatusCode}.");
            }

            var valor = await respuesta.Content.ReadFromJsonAsync<T>(Json, ct);
            return valor is null ? NoDisponible("La IA devolvió una respuesta vacía.") : valor;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "No se pudo llamar a taller-ya-ia en {Ruta}", ruta);
            return NoDisponible("La IA no respondió.");
        }
    }

    private HttpRequestMessage Pedido(string ruta, object cuerpo)
    {
        var mensaje = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(cuerpo, options: Json) };
        mensaje.Headers.Add(HeaderToken, opciones.ApiKey);
        mensaje.Headers.Add(HeaderTrace, Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"));
        if (usuario is { Autenticado: true })
        {
            // Rate limit por usuario de taller-ya-ia (los jobs sin usuario, como la traducción, no lo mandan).
            mensaje.Headers.Add(HeaderUsuario, usuario.Id.ToString());
        }

        return mensaje;
    }

    /// <summary>Errores de la IA: <c>{ codigo, mensaje }</c> o <c>{ detail }</c>. Solo para el log.</summary>
    private static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta, CancellationToken ct)
    {
        try
        {
            var error = await respuesta.Content.ReadFromJsonAsync<ErrorIa>(Json, ct);
            return error?.Codigo ?? error?.Detail?.ToString() ?? string.Empty;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or HttpRequestException)
        {
            return string.Empty;
        }
    }

    private static Error NoDisponible(string mensaje) => Error.NoDisponible(CodigosError.IaNoDisponible, mensaje);

    private sealed record RespuestaCoach(string? Respuesta, JsonElement? Receta);

    private sealed record IngredienteCrudo(string? Nombre, string? Cantidad);

    private sealed record RecetaCruda(string? Nombre, IReadOnlyList<IngredienteCrudo?>? Ingredientes, IReadOnlyList<string?>? Pasos, decimal? KcalAprox, decimal? ProteinaAprox);

    private sealed record ErrorIa(string? Codigo, string? Mensaje, JsonElement? Detail);

    private sealed record ItemIa(string? Descripcion, decimal Gramos, decimal Kcal, decimal ProteinaG, decimal CarbohidratosG, decimal GrasaG);

    private sealed record RespuestaEstimar(IReadOnlyList<ItemIa>? Items);

    private sealed record RespuestaTraducir(IReadOnlyList<string>? Traducciones);
}
