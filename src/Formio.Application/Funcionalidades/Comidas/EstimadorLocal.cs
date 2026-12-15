using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Formio.Domain.Entidades;

namespace Formio.Application.Funcionalidades.Comidas;

public sealed record ItemEstimado(Alimento Alimento, string Descripcion, decimal Gramos);

public static partial class EstimadorLocal
{
    public const decimal PorcionPorDefectoG = 100m;

    private static readonly Dictionary<string, decimal> Numeros = new()
    {
        ["un"] = 1, ["una"] = 1, ["uno"] = 1, ["medio"] = 0.5m, ["media"] = 0.5m, ["dos"] = 2, ["tres"] = 3,
        ["cuatro"] = 4, ["cinco"] = 5, ["seis"] = 6, ["siete"] = 7, ["ocho"] = 8, ["nueve"] = 9, ["diez"] = 10
    };

    private static readonly HashSet<string> Relleno =
    [
        "de", "del", "la", "el", "los", "las", "al", "a", "con", "y", "plato", "porcion", "porciones", "poco", "poquito", "algo"
    ];

    public static IReadOnlyList<ItemEstimado> Estimar(string texto, IReadOnlyList<Alimento> catalogo)
    {
        var items = new List<ItemEstimado>();
        foreach (var fragmento in Separador().Split(texto))
        {
            var limpio = fragmento.Trim();
            if (limpio.Length == 0)
            {
                continue;
            }

            var (cantidad, gramosExplicitos, resto) = ExtraerCantidad(limpio);
            var alimento = Buscar(resto, catalogo);
            if (alimento is null)
            {
                continue;
            }

            var gramos = gramosExplicitos
                ?? cantidad * (alimento.GramosPorUnidad ?? PorcionPorDefectoG);
            items.Add(new ItemEstimado(alimento, limpio, Math.Round(gramos, 0)));
        }

        return items;
    }

    public static Alimento? Buscar(string texto, IReadOnlyList<Alimento> catalogo)
    {
        var tokens = Tokens(texto);
        if (tokens.Count == 0)
        {
            return null;
        }

        Alimento? mejor = null;
        var mejorPuntaje = 0d;
        foreach (var alimento in catalogo)
        {
            var nombre = Tokens(alimento.Nombre);
            if (nombre.Count == 0)
            {
                continue;
            }

            var coincidencias = nombre.Count(n => tokens.Any(t => Coincide(t, n)));
            if (coincidencias == 0)
            {
                continue;
            }

            var puntaje = (coincidencias / (double)nombre.Count) + (coincidencias / (double)tokens.Count);
            if (puntaje > mejorPuntaje)
            {
                mejor = alimento;
                mejorPuntaje = puntaje;
            }
        }

        return mejor;
    }

    private static (decimal Cantidad, decimal? Gramos, string Resto) ExtraerCantidad(string fragmento)
    {
        var gramos = Gramos().Match(fragmento);
        if (gramos.Success)
        {
            var valor = decimal.Parse(gramos.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            var esKilo = gramos.Groups["u"].Value.StartsWith('k');
            return (1, esKilo ? valor * 1000 : valor, fragmento.Remove(gramos.Index, gramos.Length));
        }

        var numero = Numero().Match(fragmento);
        if (numero.Success)
        {
            return (decimal.Parse(numero.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture), null, fragmento[numero.Length..]);
        }

        var primera = fragmento.Split(' ', 2);
        if (Numeros.TryGetValue(Normalizar(primera[0]), out var palabra))
        {
            return (palabra, null, primera.Length > 1 ? primera[1] : string.Empty);
        }

        return (1, null, fragmento);
    }

    private static List<string> Tokens(string texto) =>
        Normalizar(texto)
            .Split([' ', '-', '/', '(', ')', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => !Relleno.Contains(t) && !Numeros.ContainsKey(t))
            .ToList();

    private static bool Coincide(string a, string b) =>
        a == b || a + "s" == b || b + "s" == a || a + "es" == b || b + "es" == a;

    public static string Normalizar(string texto)
    {
        var descompuesto = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@",|;|\+|\n|\s+y\s+|\s+con\s+|\s+e\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Separador();

    [GeneratedRegex(@"(?<n>\d+(?:[.,]\d+)?)\s*(?<u>kg|kilos?|g|gr|grs|gramos?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Gramos();

    [GeneratedRegex(@"^\s*(?<n>\d+(?:[.,]\d+)?)\s*")]
    private static partial Regex Numero();
}
