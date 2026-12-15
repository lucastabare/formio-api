namespace Formio.Domain.Gimnasio;

public sealed record ObjetivoCinta(
    int Nivel,
    int Minutos,
    decimal VelocidadMinKmh,
    decimal VelocidadMaxKmh,
    decimal InclinacionMinPct,
    decimal InclinacionMaxPct)
{
    public decimal VelocidadMediaKmh => (VelocidadMinKmh + VelocidadMaxKmh) / 2m;

    public decimal InclinacionMediaPct => (InclinacionMinPct + InclinacionMaxPct) / 2m;
}

/// <param name="Numero">Semana del plan, 1 = la de la primera sesión.</param>
/// <param name="DiasCompletos">Días de la semana en que la suma de minutos llegó a los del nivel.</param>
public sealed record SemanaCinta(DateOnly Inicio, int Numero, int Nivel, int DiasCompletos, int Minutos)
{
    public bool Completa => DiasCompletos >= PlanCinta.DiasParaAvanzar;

    public DateOnly Fin => Inicio.AddDays(6);
}

public sealed record EstadoPlanCinta(SemanaCinta SemanaActual, ObjetivoCinta Objetivo, IReadOnlyList<SemanaCinta> Semanas);

/// <summary>
/// Plan progresivo de caminata en cinta para las dailys. Semanas de lunes a domingo; la semana 1 es la de la primera
/// sesión. Se sube un nivel solo si la semana anterior tuvo al menos 3 días completos; si no, se repite.
/// </summary>
public static class PlanCinta
{
    public const int DiasParaAvanzar = 3;
    public const decimal VelocidadMaximaKmh = 4.5m;

    public static readonly IReadOnlyList<ObjetivoCinta> Niveles =
    [
        new(1, 15, 3.0m, 3.0m, 0m, 0m),
        new(2, 20, 3.2m, 3.2m, 1m, 1m),
        new(3, 25, 3.5m, 3.5m, 2m, 2m),
        new(4, 30, 3.5m, 4.0m, 2m, 3m)
    ];

    public static int NivelMaximo => Niveles.Count;

    public static ObjetivoCinta Objetivo(int nivel) => Niveles[Math.Clamp(nivel, 1, NivelMaximo) - 1];

    public static DateOnly Lunes(DateOnly fecha) => fecha.AddDays(-(((int)fecha.DayOfWeek + 6) % 7));

    public static EstadoPlanCinta Calcular(IEnumerable<(DateOnly Fecha, int Minutos)> sesiones, DateOnly hoy)
    {
        var minutosPorDia = sesiones
            .Where(s => s.Fecha <= hoy)
            .GroupBy(s => s.Fecha)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Minutos));

        var lunesHoy = Lunes(hoy);
        var inicio = minutosPorDia.Count == 0 ? lunesHoy : Lunes(minutosPorDia.Keys.Min());

        var semanas = new List<SemanaCinta>();
        var nivel = 1;
        var numero = 1;
        for (var lunes = inicio; lunes <= lunesHoy; lunes = lunes.AddDays(7), numero++)
        {
            var objetivo = Objetivo(nivel);
            var dias = Enumerable.Range(0, 7).Select(i => minutosPorDia.GetValueOrDefault(lunes.AddDays(i))).ToList();
            var semana = new SemanaCinta(lunes, numero, nivel, dias.Count(m => m >= objetivo.Minutos), dias.Sum());
            semanas.Add(semana);

            if (semana.Completa)
            {
                nivel = Math.Min(nivel + 1, NivelMaximo);
            }
        }

        var actual = semanas[^1];
        return new EstadoPlanCinta(actual, Objetivo(actual.Nivel), semanas);
    }
}
