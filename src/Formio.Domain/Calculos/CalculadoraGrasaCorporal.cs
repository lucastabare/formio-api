using Formio.Domain.Enums;

namespace Formio.Domain.Calculos;

public static class CalculadoraGrasaCorporal
{
    public static decimal? UsNavy(Sexo sexo, decimal alturaCm, decimal cinturaCm, decimal cuelloCm, decimal? caderaCm)
    {
        double resultado;
        if (sexo == Sexo.Masculino)
        {
            var diferencia = (double)(cinturaCm - cuelloCm);
            if (diferencia <= 0)
            {
                return null;
            }

            resultado = 495 / (1.0324 - (0.19077 * Math.Log10(diferencia)) + (0.15456 * Math.Log10((double)alturaCm))) - 450;
        }
        else
        {
            if (caderaCm is null)
            {
                return null;
            }

            var suma = (double)(cinturaCm + caderaCm.Value - cuelloCm);
            if (suma <= 0)
            {
                return null;
            }

            resultado = 495 / (1.29579 - (0.35004 * Math.Log10(suma)) + (0.22100 * Math.Log10((double)alturaCm))) - 450;
        }

        if (double.IsNaN(resultado) || resultado is <= 0 or >= 75)
        {
            return null;
        }

        return Math.Round((decimal)resultado, 1);
    }
}
