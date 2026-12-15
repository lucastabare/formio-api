using Formio.Domain.Enums;

namespace Formio.Domain.Calculos;

public sealed record LogroNuevo(TipoLogro Tipo, string Titulo, string Descripcion, decimal Valor);

public static class CalculadoraLogros
{
    public static IReadOnlyList<LogroNuevo> Evaluar(
        decimal pesoInicialKg,
        decimal? minimoAnteriorKg,
        decimal pesoNuevoKg,
        int mayorKgLogrado)
    {
        var logros = new List<LogroNuevo>();

        var kgBajados = (int)Math.Floor(pesoInicialKg - pesoNuevoKg);
        for (var kg = mayorKgLogrado + 1; kg <= kgBajados; kg++)
        {
            logros.Add(new LogroNuevo(
                TipoLogro.KgBajado,
                kg == 1 ? "¡Primer kilo menos!" : $"¡{kg} kilos menos!",
                $"Ya bajaste {kg} kg desde que empezaste ({pesoInicialKg:0.0} kg).",
                kg));
        }

        if (minimoAnteriorKg is not null && pesoNuevoKg < minimoAnteriorKg.Value)
        {
            logros.Add(new LogroNuevo(
                TipoLogro.NuevoMinimo,
                "Nuevo mínimo",
                $"{pesoNuevoKg:0.0} kg es tu peso más bajo registrado (antes {minimoAnteriorKg.Value:0.0} kg).",
                pesoNuevoKg));
        }

        return logros;
    }
}
