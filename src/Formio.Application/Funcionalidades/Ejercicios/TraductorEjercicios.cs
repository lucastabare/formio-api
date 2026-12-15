using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Microsoft.Extensions.Logging;

namespace Formio.Application.Funcionalidades.Ejercicios;

/// <summary>
/// Traduce nombre e instrucciones de los ejercicios con <c>POST /v1/formio/traducir</c> respetando su rate limit propio:
/// pedidos chicos (cada paso de las instrucciones es un texto), una pausa mínima entre pedidos, <c>Retry-After</c> en los
/// 429 por minuto, reintentos con espera creciente si la IA no está disponible y corte si se agotó el cupo mensual.
/// Lo que no se traduce queda en inglés y lo completa la próxima importación. Una instancia por importación.
/// </summary>
internal sealed class TraductorEjercicios(
    IClienteIa ia,
    IEspera espera,
    IReloj reloj,
    ILogger logger,
    Func<string, CancellationToken, Task> avisarEspera)
{
    /// <summary>Límites de la IA: 100 textos, 5000 caracteres por texto y 40000 por pedido. Acá se usan menores para que
    /// cada pedido responda rápido (la IA corta a los 55 s).</summary>
    public const int MaxTextosPorPedido = 40;
    public const int MaxCaracteresPorPedido = 6000;
    public const int MaxCaracteresPorTexto = 4500;
    public const int MaxIntentos = 5;

    public static readonly TimeSpan PausaEntrePedidos = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan EsperaPorDefecto429 = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan EsperaBaseNoDisponible = TimeSpan.FromSeconds(5);

    private DateTime? ultimoPedidoUtc;

    public bool CupoAgotado { get; private set; }

    public int Pedidos { get; private set; }

    private sealed record Pendiente(Ejercicio Ejercicio, bool ConNombre, IReadOnlyList<string> Pasos)
    {
        public IEnumerable<string> Textos => ConNombre ? Pasos.Prepend(Ejercicio.Nombre) : Pasos;

        public int Caracteres => Textos.Sum(t => t.Length);

        public int Cantidad => Pasos.Count + (ConNombre ? 1 : 0);
    }

    public static bool NecesitaTraduccion(Ejercicio e) =>
        e.NombreEs is null || (e.InstruccionesEs is null && !string.IsNullOrWhiteSpace(e.Instrucciones));

    /// <summary>Traduce lo que falte de cada ejercicio. Devuelve cuántos quedaron completos.</summary>
    public async Task<int> TraducirAsync(IReadOnlyList<Ejercicio> ejercicios, CancellationToken ct)
    {
        if (!ia.EstaConfigurado || CupoAgotado)
        {
            return 0;
        }

        var pendientes = ejercicios.Where(NecesitaTraduccion).Select(Preparar).Where(p => p.Cantidad > 0).ToList();
        var completos = 0;
        foreach (var pedido in Agrupar(pendientes))
        {
            var textos = pedido.SelectMany(p => p.Textos).ToList();
            var traducciones = await PedirAsync(textos, ct);
            if (traducciones is null)
            {
                if (CupoAgotado)
                {
                    break;
                }

                continue;
            }

            var i = 0;
            foreach (var p in pedido)
            {
                var nombre = p.ConNombre ? traducciones[i++] : null;
                var pasos = traducciones.Skip(i).Take(p.Pasos.Count).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).ToList();
                i += p.Pasos.Count;
                p.Ejercicio.Traducir(nombre, pasos.Count == 0 ? null : string.Join('\n', pasos));
                if (!NecesitaTraduccion(p.Ejercicio))
                {
                    completos++;
                }
            }
        }

        return completos;
    }

    private Pendiente Preparar(Ejercicio e)
    {
        var pasos = e.InstruccionesEs is null && !string.IsNullOrWhiteSpace(e.Instrucciones)
            ? e.Instrucciones.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        if (pasos.Any(p => p.Length > MaxCaracteresPorTexto))
        {
            logger.LogWarning("Las instrucciones de {IdExterno} tienen un paso demasiado largo: quedan en inglés", e.IdExterno);
            pasos = [];
        }

        var conNombre = e.NombreEs is null && e.Nombre.Length <= MaxCaracteresPorTexto;
        return new Pendiente(e, conNombre, pasos);
    }

    /// <summary>Arma pedidos sin partir un ejercicio entre dos; uno que solo ya supera el tope va en su propio pedido.</summary>
    private static IEnumerable<List<Pendiente>> Agrupar(IEnumerable<Pendiente> pendientes)
    {
        var actual = new List<Pendiente>();
        int textos = 0, caracteres = 0;
        foreach (var p in pendientes)
        {
            if (actual.Count > 0 && (textos + p.Cantidad > MaxTextosPorPedido || caracteres + p.Caracteres > MaxCaracteresPorPedido))
            {
                yield return actual;
                actual = [];
                textos = 0;
                caracteres = 0;
            }

            actual.Add(p);
            textos += p.Cantidad;
            caracteres += p.Caracteres;
        }

        if (actual.Count > 0)
        {
            yield return actual;
        }
    }

    private async Task<IReadOnlyList<string>?> PedirAsync(IReadOnlyList<string> textos, CancellationToken ct)
    {
        for (var intento = 1; intento <= MaxIntentos; intento++)
        {
            await RespetarPausaAsync(ct);
            var respuesta = await ia.TraducirAsync(textos, ct);
            ultimoPedidoUtc = reloj.UtcAhora;
            Pedidos++;

            switch (respuesta.Estado)
            {
                case EstadoTraduccionIa.Ok when respuesta.Traducciones.Count == textos.Count:
                    return respuesta.Traducciones;

                case EstadoTraduccionIa.Ok:
                    logger.LogWarning("La IA devolvió {Recibidas} traducciones para {Enviadas} textos", respuesta.Traducciones.Count, textos.Count);
                    await EsperarAsync(Backoff(intento), "reintentoTraduccion", ct);
                    break;

                case EstadoTraduccionIa.LimitePorMinuto:
                    var espera = respuesta.ReintentarEn is { } r && r > TimeSpan.Zero ? r : EsperaPorDefecto429;
                    logger.LogInformation("Rate limit de traducción: se espera {Segundos} s", espera.TotalSeconds);
                    await EsperarAsync(espera > EsperaMaxima ? EsperaMaxima : espera, "esperandoLimiteIa", ct);
                    break;

                case EstadoTraduccionIa.NoDisponible:
                    logger.LogWarning("Traducción no disponible (intento {Intento}): {Detalle}", intento, respuesta.Detalle);
                    await EsperarAsync(Backoff(intento), "reintentoTraduccion", ct);
                    break;

                case EstadoTraduccionIa.CupoMensualAgotado:
                    logger.LogWarning("Se agotó el cupo mensual de la IA: el resto de los ejercicios queda en inglés");
                    CupoAgotado = true;
                    return null;

                default:
                    logger.LogWarning("La IA rechazó la traducción: {Detalle}", respuesta.Detalle);
                    return null;
            }
        }

        logger.LogWarning("No se pudieron traducir {Cantidad} textos después de {Intentos} intentos", textos.Count, MaxIntentos);
        return null;
    }

    private static TimeSpan Backoff(int intento)
    {
        var espera = EsperaBaseNoDisponible * Math.Pow(2, intento - 1);
        return espera > EsperaMaxima ? EsperaMaxima : espera;
    }

    private async Task RespetarPausaAsync(CancellationToken ct)
    {
        if (ultimoPedidoUtc is not { } ultimo)
        {
            return;
        }

        var faltante = PausaEntrePedidos - (reloj.UtcAhora - ultimo);
        if (faltante > TimeSpan.Zero)
        {
            await espera.EsperarAsync(faltante, ct);
        }
    }

    private async Task EsperarAsync(TimeSpan duracion, string etapa, CancellationToken ct)
    {
        await avisarEspera(etapa, ct);
        await espera.EsperarAsync(duracion, ct);
    }
}
