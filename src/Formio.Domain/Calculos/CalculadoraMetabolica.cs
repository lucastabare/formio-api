using Formio.Domain.Enums;

namespace Formio.Domain.Calculos;

public sealed record DatosMetabolicos(
    Sexo Sexo,
    int Edad,
    decimal AlturaCm,
    decimal PesoKg,
    NivelActividad NivelActividad,
    decimal? PesoObjetivoKg,
    decimal RitmoObjetivoKgSemana);

public sealed record MetricasMetabolicas(
    decimal Imc,
    int TmbKcal,
    int TdeeKcal,
    int KcalObjetivo,
    int ProteinaObjetivoG);

public static class CalculadoraMetabolica
{
    public const decimal KcalPorKgGrasa = 7700m;
    public const decimal DeficitMaximoSobreTdee = 0.25m;
    public const decimal ProteinaPorKg = 1.6m;
    public const int PisoKcalHombre = 1500;
    public const int PisoKcalMujer = 1200;

    public static decimal FactorActividad(NivelActividad nivel) => nivel switch
    {
        NivelActividad.Sedentario => 1.2m,
        NivelActividad.Ligero => 1.375m,
        NivelActividad.Moderado => 1.55m,
        NivelActividad.Activo => 1.725m,
        NivelActividad.MuyActivo => 1.9m,
        _ => throw new ArgumentOutOfRangeException(nameof(nivel), nivel, null)
    };

    public static decimal Imc(decimal pesoKg, decimal alturaCm)
    {
        var metros = alturaCm / 100m;
        return Math.Round(pesoKg / (metros * metros), 1);
    }

    public static string CategoriaImc(decimal imc) => imc switch
    {
        < 18.5m => "bajoPeso",
        < 25m => "normal",
        < 30m => "sobrepeso",
        < 35m => "obesidadI",
        < 40m => "obesidadII",
        _ => "obesidadIII"
    };

    public static decimal Tmb(Sexo sexo, decimal pesoKg, decimal alturaCm, int edad)
    {
        var baseKcal = (10m * pesoKg) + (6.25m * alturaCm) - (5m * edad);
        return sexo == Sexo.Masculino ? baseKcal + 5m : baseKcal - 161m;
    }

    public static MetricasMetabolicas Calcular(DatosMetabolicos datos)
    {
        var imc = Imc(datos.PesoKg, datos.AlturaCm);
        var tmb = Tmb(datos.Sexo, datos.PesoKg, datos.AlturaCm, datos.Edad);
        var tdee = tmb * FactorActividad(datos.NivelActividad);

        var deficit = Math.Min(datos.RitmoObjetivoKgSemana * KcalPorKgGrasa / 7m, tdee * DeficitMaximoSobreTdee);
        var piso = datos.Sexo == Sexo.Masculino ? PisoKcalHombre : PisoKcalMujer;
        var objetivo = Math.Min(Math.Max(tdee - deficit, piso), tdee);

        var pesoReferencia = imc < 30m
            ? datos.PesoKg
            : datos.PesoObjetivoKg ?? PesoParaImc(25m, datos.AlturaCm);

        return new MetricasMetabolicas(
            imc,
            (int)Math.Round(tmb, MidpointRounding.AwayFromZero),
            (int)Math.Round(tdee, MidpointRounding.AwayFromZero),
            (int)(Math.Round(objetivo / 10m, MidpointRounding.AwayFromZero) * 10m),
            (int)Math.Round(pesoReferencia * ProteinaPorKg, MidpointRounding.AwayFromZero));
    }

    public static decimal PesoParaImc(decimal imc, decimal alturaCm)
    {
        var metros = alturaCm / 100m;
        return Math.Round(imc * metros * metros, 1);
    }
}
