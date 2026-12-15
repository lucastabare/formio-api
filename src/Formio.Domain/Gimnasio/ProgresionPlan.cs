using Formio.Domain.Enums;

namespace Formio.Domain.Gimnasio;

public sealed record Prescripcion(
    int Series,
    int? RepsMin,
    int? RepsMax,
    int? DuracionSeg,
    int? DuracionMin,
    int DescansoSeg,
    bool PermiteSubirCarga,
    string Indicacion);

public static class ProgresionPlan
{
    public static int Semana(DateOnly fechaInicio, DateOnly fecha) =>
        fecha < fechaInicio ? 0 : ((fecha.DayNumber - fechaInicio.DayNumber) / 7) + 1;

    public static FasePlan Fase(int semana) => semana switch
    {
        <= 2 => FasePlan.Tecnica,
        <= 8 => FasePlan.Progresion,
        _ => FasePlan.Consolidacion
    };

    public static Prescripcion Prescribir(TipoEjercicioPlan tipo, int semana, int? duracionMinBase, bool esCalentamiento)
    {
        var fase = Fase(semana);
        return tipo switch
        {
            TipoEjercicioPlan.Fuerza => fase switch
            {
                FasePlan.Tecnica => new Prescripcion(2, 12, 15, null, null, 90, false,
                    "Técnica: carga liviana (RPE 6), que te sobren 4 reps. No subas el peso."),
                FasePlan.Progresion => new Prescripcion(3, 10, 12, null, null, 90, true,
                    "Si completás las 3 series con 12 reps, la próxima vez subí la carga."),
                _ => new Prescripcion(3, 8, 12, null, null, 120, true,
                    "Si completás las 3 series con 12 reps, la próxima vez subí la carga.")
            },
            TipoEjercicioPlan.Core => fase switch
            {
                FasePlan.Tecnica => new Prescripcion(2, null, null, 25, null, 60, false, "Postura antes que tiempo."),
                FasePlan.Progresion => new Prescripcion(3, null, null, 35, null, 60, false, "Sumá 5 s cuando te resulte cómodo."),
                _ => new Prescripcion(3, null, null, 50, null, 60, false, "Sumá 5 s cuando te resulte cómodo.")
            },
            _ => new Prescripcion(1, null, null, null, DuracionCardio(duracionMinBase ?? 10, fase, esCalentamiento), 0, false,
                esCalentamiento ? "Entrada en calor suave." : "Bajo impacto: caminata inclinada, bici o elíptico. Sin correr ni saltar.")
        };
    }

    private static int DuracionCardio(int baseMin, FasePlan fase, bool esCalentamiento) =>
        esCalentamiento
            ? baseMin
            : fase switch
            {
                FasePlan.Tecnica => baseMin,
                FasePlan.Progresion => baseMin + 5,
                _ => baseMin + 10
            };
}
