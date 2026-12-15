using Formio.Domain.Enums;

namespace Formio.Domain.Gimnasio;

public sealed record DiaPlan(TipoDia Tipo, string? CodigoRutina, int Semana);

public static class CalendarioPlan
{
    public static DiaPlan Resolver(
        DateOnly fecha,
        DateOnly fechaInicio,
        IReadOnlyCollection<DayOfWeek> diasGym,
        DayOfWeek? diaCardio)
    {
        var semana = ProgresionPlan.Semana(fechaInicio, fecha);
        if (semana == 0)
        {
            return new DiaPlan(TipoDia.Descanso, null, 0);
        }

        if (diasGym.Contains(fecha.DayOfWeek))
        {
            var previos = DiasDeGymEntre(fechaInicio, fecha, diasGym);
            var codigo = previos % 2 == 0 ? PlantillaPlanPrincipiante.CodigoA : PlantillaPlanPrincipiante.CodigoB;
            return new DiaPlan(TipoDia.Fuerza, codigo, semana);
        }

        if (diaCardio == fecha.DayOfWeek && semana >= PlantillaPlanPrincipiante.SemanaInicioCardio)
        {
            return new DiaPlan(TipoDia.Cardio, PlantillaPlanPrincipiante.CodigoCardio, semana);
        }

        return new DiaPlan(TipoDia.Descanso, null, semana);
    }

    public static bool EsDiaDeEntrenamiento(DateOnly fecha, DateOnly fechaInicio, IReadOnlyCollection<DayOfWeek> diasGym, DayOfWeek? diaCardio) =>
        Resolver(fecha, fechaInicio, diasGym, diaCardio).Tipo != TipoDia.Descanso;

    private static int DiasDeGymEntre(DateOnly desde, DateOnly hastaExclusivo, IReadOnlyCollection<DayOfWeek> diasGym)
    {
        var total = hastaExclusivo.DayNumber - desde.DayNumber;
        var semanasCompletas = total / 7;
        var cantidad = semanasCompletas * diasGym.Count;
        for (var dia = desde.AddDays(semanasCompletas * 7); dia < hastaExclusivo; dia = dia.AddDays(1))
        {
            if (diasGym.Contains(dia.DayOfWeek))
            {
                cantidad++;
            }
        }

        return cantidad;
    }
}
