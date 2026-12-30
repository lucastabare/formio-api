using Formio.Domain.Enums;

namespace Formio.Domain.Gimnasio;

public sealed record PuestoPlantilla(
    string Clave,
    string Nombre,
    TipoEjercicioPlan Tipo,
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

    // El ejercicio del catálogo de cada puesto (por su clave) está en EquivalenciasCatalogoPlan.
    private static PuestoPlantilla Fuerza(string clave, string nombre, decimal incremento, string? notas = null) =>
        new(clave, nombre, TipoEjercicioPlan.Fuerza, incremento, null, false, notas);

    private static PuestoPlantilla Core(string clave, string nombre, string? notas = null) =>
        new(clave, nombre, TipoEjercicioPlan.Core, 0m, null, false, notas);

    private static PuestoPlantilla Cardio(string clave, string nombre, int minutos, bool calentamiento, string? notas = null) =>
        new(clave, nombre, TipoEjercicioPlan.Cardio, 0m, minutos, calentamiento, notas);

    public static IReadOnlyList<RutinaPlantilla> Rutinas { get; } =
    [
        new(CodigoA, "Cuerpo completo A",
        [
            Cardio("calentamiento-bici", "Bici fija (entrada en calor)", 8, true, "Ritmo suave, que puedas hablar."),
            Fuerza("prensa-piernas", "Prensa de piernas", 5m, "Bajá hasta 90° de rodilla, sin despegar la cadera."),
            Fuerza("press-pecho-maquina", "Press de pecho en máquina", 2.5m),
            Fuerza("jalon-pecho", "Jalón al pecho", 2.5m),
            Fuerza("puente-gluteos", "Puente de glúteos", 2.5m, "Sin peso las primeras semanas."),
            Fuerza("press-hombros-mancuernas", "Press de hombros sentado con mancuernas", 2.5m),
            Core("plancha", "Plancha", "Podés apoyar rodillas al principio."),
            Cardio("caminata-inclinada-final", "Caminata inclinada en cinta", 10, false, "Inclinación 6-10 %, 4-5 km/h. Sin correr.")
        ]),
        new(CodigoB, "Cuerpo completo B",
        [
            Cardio("calentamiento-eliptico", "Elíptico (entrada en calor)", 8, true, "Ritmo suave."),
            Fuerza("sentadilla-goblet-cajon", "Sentadilla goblet a cajón", 2.5m, "Sentate apenas en el cajón y subí."),
            Fuerza("remo-polea-sentado", "Remo sentado en polea", 2.5m),
            Fuerza("press-inclinado-mancuernas", "Press inclinado con mancuernas", 2.5m),
            Fuerza("curl-femoral", "Curl femoral", 5m),
            Fuerza("extension-cuadriceps", "Extensión de cuádriceps", 5m),
            Core("dead-bug", "Dead bug", "Zona lumbar pegada al piso."),
            Cardio("bici-final", "Bici fija", 10, false)
        ]),
        new(CodigoCardio, "Cardio de bajo impacto",
        [
            Cardio("caminata-inclinada", "Caminata inclinada en cinta", 35, false, "Alternativa: elíptico o bici, mismo tiempo. Sin correr ni saltar.")
        ])
    ];

    public static RutinaPlantilla Rutina(string codigo) =>
        Rutinas.First(r => string.Equals(r.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
}
