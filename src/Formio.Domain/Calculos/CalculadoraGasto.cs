namespace Formio.Domain.Calculos;

/// <summary>Gasto energético estimado de la actividad.</summary>
public static class CalculadoraGasto
{
    public const decimal MetFuerza = 3.5m;
    public const decimal MetCardio = 5.0m;
    public const int DuracionMaximaGymMin = 180;

    /// <summary>
    /// Ecuación ACSM de caminata: VO2 (ml/kg/min) = 0,1·v + 1,8·v·g + 3,5, con v en m/min y g la pendiente decimal;
    /// kcal/min = VO2 · peso / 1000 · 5.
    /// </summary>
    public static decimal KcalPorMinutoCaminata(decimal velocidadKmh, decimal inclinacionPct, decimal pesoKg)
    {
        var v = velocidadKmh * 1000m / 60m;
        var g = inclinacionPct / 100m;
        var vo2 = 0.1m * v + 1.8m * v * g + 3.5m;
        return vo2 * pesoKg / 1000m * 5m;
    }

    public static decimal KcalCaminata(int minutos, decimal velocidadKmh, decimal inclinacionPct, decimal pesoKg) =>
        Math.Round(KcalPorMinutoCaminata(velocidadKmh, inclinacionPct, pesoKg) * minutos, 1);

    /// <summary>kcal = MET × peso (kg) × horas.</summary>
    public static decimal KcalPorMet(decimal met, decimal pesoKg, decimal minutos) =>
        Math.Round(met * pesoKg * minutos / 60m, 1);

    public static decimal KcalSesionGym(string codigoRutina, decimal pesoKg, decimal minutos) =>
        KcalPorMet(
            string.Equals(codigoRutina, "Cardio", StringComparison.OrdinalIgnoreCase) ? MetCardio : MetFuerza,
            pesoKg,
            Math.Clamp(minutos, 0m, DuracionMaximaGymMin));
}
