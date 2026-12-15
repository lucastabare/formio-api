using Formio.Domain.Enums;

namespace Formio.Domain.Gimnasio;

public sealed record PuestoPlantilla(
    string Clave,
    string Nombre,
    TipoEjercicioPlan Tipo,
    IReadOnlyList<string> Candidatos,
    IReadOnlyList<string> TerminosBusqueda,
    decimal IncrementoKg,
    int? DuracionMinBase,
    bool EsCalentamiento,
    string? Notas);

public sealed record RutinaPlantilla(string Codigo, string Nombre, IReadOnlyList<PuestoPlantilla> Puestos);

public static class PlantillaPlanPrincipiante
{
    public const string CodigoA = "A";
    public const string CodigoB = "B";
    public const string CodigoCardio = "Cardio";
    public const int SemanaInicioCardio = 5;

    public const string Descripcion =
        "Cuerpo completo 3 días por semana, rutinas A/B alternadas, bajo impacto para principiante con sobrepeso. "
        + "Semanas 1-2 técnica liviana, 3-8 sube la carga al completar todas las reps, desde el mes 2 suma un día de cardio.";

    private static PuestoPlantilla Fuerza(string clave, string nombre, decimal incremento, string[] candidatos, string[] terminos, string? notas = null) =>
        new(clave, nombre, TipoEjercicioPlan.Fuerza, candidatos, terminos, incremento, null, false, notas);

    private static PuestoPlantilla Core(string clave, string nombre, string[] candidatos, string[] terminos, string? notas = null) =>
        new(clave, nombre, TipoEjercicioPlan.Core, candidatos, terminos, 0m, null, false, notas);

    private static PuestoPlantilla Cardio(string clave, string nombre, int minutos, bool calentamiento, string[] candidatos, string[] terminos, string? notas = null) =>
        new(clave, nombre, TipoEjercicioPlan.Cardio, candidatos, terminos, 0m, minutos, calentamiento, notas);

    public static IReadOnlyList<RutinaPlantilla> Rutinas { get; } =
    [
        new(CodigoA, "Cuerpo completo A",
        [
            Cardio("calentamiento-bici", "Bici fija (entrada en calor)", 8, true,
                ["Bicycling_Stationary", "Recumbent_Bike"], ["stationary", "bike"], "Ritmo suave, que puedas hablar."),
            Fuerza("prensa-piernas", "Prensa de piernas", 5m,
                ["Leg_Press", "Narrow_Stance_Leg_Press"], ["leg press"], "Bajá hasta 90° de rodilla, sin despegar la cadera."),
            Fuerza("press-pecho-maquina", "Press de pecho en máquina", 2.5m,
                ["Leverage_Chest_Press", "Machine_Bench_Press"], ["chest press"]),
            Fuerza("jalon-pecho", "Jalón al pecho", 2.5m,
                ["Wide-Grip_Lat_Pulldown", "Close-Grip_Front_Lat_Pulldown", "Full_Range-Of-Motion_Lat_Pulldown"], ["lat pulldown", "pulldown"]),
            Fuerza("puente-gluteos", "Puente de glúteos", 2.5m,
                ["Butt_Lift_Bridge", "Barbell_Glute_Bridge"], ["glute bridge", "bridge"], "Sin peso las primeras semanas."),
            Fuerza("press-hombros-mancuernas", "Press de hombros sentado con mancuernas", 2.5m,
                ["Seated_Dumbbell_Press", "Dumbbell_Shoulder_Press"], ["dumbbell shoulder press", "seated dumbbell press"]),
            Core("plancha", "Plancha", ["Plank"], ["plank"], "Podés apoyar rodillas al principio."),
            Cardio("caminata-inclinada-final", "Caminata inclinada en cinta", 10, false,
                ["Walking_Treadmill"], ["treadmill", "walking"], "Inclinación 6-10 %, 4-5 km/h. Sin correr.")
        ]),
        new(CodigoB, "Cuerpo completo B",
        [
            Cardio("calentamiento-eliptico", "Elíptico (entrada en calor)", 8, true,
                ["Elliptical_Trainer"], ["elliptical"], "Ritmo suave."),
            Fuerza("sentadilla-goblet-cajon", "Sentadilla goblet a cajón", 2.5m,
                ["Goblet_Squat", "Dumbbell_Squat_To_A_Bench"], ["goblet squat", "squat to a bench"], "Sentate apenas en el cajón y subí."),
            Fuerza("remo-polea-sentado", "Remo sentado en polea", 2.5m,
                ["Seated_Cable_Rows"], ["seated cable row", "cable row"]),
            Fuerza("press-inclinado-mancuernas", "Press inclinado con mancuernas", 2.5m,
                ["Incline_Dumbbell_Press"], ["incline dumbbell press"]),
            Fuerza("curl-femoral", "Curl femoral", 5m,
                ["Seated_Leg_Curl", "Lying_Leg_Curls"], ["leg curl"]),
            Fuerza("extension-cuadriceps", "Extensión de cuádriceps", 5m,
                ["Leg_Extensions"], ["leg extension"]),
            Core("dead-bug", "Dead bug", ["Dead_Bug"], ["dead bug"], "Zona lumbar pegada al piso."),
            Cardio("bici-final", "Bici fija", 10, false,
                ["Recumbent_Bike", "Bicycling_Stationary"], ["recumbent", "stationary", "bike"])
        ]),
        new(CodigoCardio, "Cardio de bajo impacto",
        [
            Cardio("caminata-inclinada", "Caminata inclinada en cinta", 35, false,
                ["Walking_Treadmill"], ["treadmill", "walking"], "Alternativa: elíptico o bici, mismo tiempo. Sin correr ni saltar.")
        ])
    ];

    public static RutinaPlantilla Rutina(string codigo) =>
        Rutinas.First(r => string.Equals(r.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
}
