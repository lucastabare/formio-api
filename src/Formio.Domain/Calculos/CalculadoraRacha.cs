namespace Formio.Domain.Calculos;

public sealed record ResultadoRacha(int Actual, DateOnly? UltimaFecha);

public static class CalculadoraRacha
{
    public const int DiasMaximos = 730;

    public static ResultadoRacha Calcular(
        IReadOnlyCollection<DateOnly> fechasCompletadas,
        Func<DateOnly, bool> esDiaProgramado,
        DateOnly hoy,
        DateOnly? desde = null)
    {
        var completadas = fechasCompletadas.ToHashSet();
        var limite = desde ?? hoy.AddDays(-DiasMaximos);
        var racha = 0;
        DateOnly? ultima = null;

        for (var dia = hoy; dia >= limite; dia = dia.AddDays(-1))
        {
            var completo = completadas.Contains(dia);
            if (completo)
            {
                racha++;
                ultima ??= dia;
                continue;
            }

            if (esDiaProgramado(dia) && dia != hoy)
            {
                break;
            }
        }

        return new ResultadoRacha(racha, ultima);
    }
}
