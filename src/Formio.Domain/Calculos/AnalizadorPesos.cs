namespace Formio.Domain.Calculos;

public sealed record PesoDiario(DateOnly Fecha, decimal PesoKg);

public sealed record PuntoTendencia(DateOnly Fecha, decimal PesoKg, decimal MediaMovil7);

public sealed record ProgresoObjetivo(decimal? KgBajados, decimal? KgParaObjetivo, decimal? ProgresoPct);

public static class AnalizadorPesos
{
    public const int VentanaDias = 7;

    public static IReadOnlyList<PesoDiario> Diarios(IEnumerable<(DateTime FechaHora, decimal PesoKg)> pesajes) =>
        pesajes
            .GroupBy(p => DateOnly.FromDateTime(p.FechaHora))
            .Select(g => new PesoDiario(g.Key, g.OrderBy(p => p.FechaHora).Last().PesoKg))
            .OrderBy(p => p.Fecha)
            .ToList();

    public static decimal? MediaMovilEn(DateOnly fecha, IReadOnlyList<PesoDiario> diarios)
    {
        var desde = fecha.AddDays(-(VentanaDias - 1));
        var ventana = diarios.Where(d => d.Fecha >= desde && d.Fecha <= fecha).ToList();
        return ventana.Count == 0 ? null : Math.Round(ventana.Average(d => d.PesoKg), 2);
    }

    public static IReadOnlyList<PuntoTendencia> ConMediaMovil(IReadOnlyList<PesoDiario> diarios) =>
        diarios
            .Select(d => new PuntoTendencia(d.Fecha, d.PesoKg, MediaMovilEn(d.Fecha, diarios)!.Value))
            .ToList();

    public static decimal? TendenciaSemanal(IReadOnlyList<PesoDiario> diarios)
    {
        if (diarios.Count == 0)
        {
            return null;
        }

        var ultimo = diarios[^1].Fecha;
        var actual = MediaMovilEn(ultimo, diarios);
        var anterior = MediaMovilEn(ultimo.AddDays(-VentanaDias), diarios);
        return actual is null || anterior is null ? null : Math.Round(actual.Value - anterior.Value, 2);
    }

    public static ProgresoObjetivo Progreso(decimal? inicialKg, decimal? actualKg, decimal? objetivoKg)
    {
        if (actualKg is null)
        {
            return new ProgresoObjetivo(null, null, null);
        }

        decimal? bajados = inicialKg is null ? null : Math.Round(inicialKg.Value - actualKg.Value, 2);
        decimal? faltan = objetivoKg is null ? null : Math.Round(Math.Max(actualKg.Value - objetivoKg.Value, 0m), 2);

        decimal? porcentaje = null;
        if (inicialKg is not null && objetivoKg is not null && inicialKg.Value > objetivoKg.Value)
        {
            var avance = (inicialKg.Value - actualKg.Value) / (inicialKg.Value - objetivoKg.Value) * 100m;
            porcentaje = Math.Round(Math.Clamp(avance, 0m, 100m), 1);
        }

        return new ProgresoObjetivo(bajados, faltan, porcentaje);
    }

    public static DateOnly? FechaEstimadaObjetivo(DateOnly hoy, decimal? kgParaObjetivo, decimal? tendenciaSemanalKg)
    {
        if (kgParaObjetivo is null || tendenciaSemanalKg is null || kgParaObjetivo <= 0 || tendenciaSemanalKg >= 0)
        {
            return null;
        }

        var semanas = kgParaObjetivo.Value / Math.Abs(tendenciaSemanalKg.Value);
        var dias = (int)Math.Ceiling(semanas * 7m);
        return dias > 3650 ? null : hoy.AddDays(dias);
    }
}
