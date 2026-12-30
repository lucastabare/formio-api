namespace Formio.Domain.Gimnasio;

/// <summary>Un puesto de la plantilla y su ejercicio en el catálogo importado (o ninguno).</summary>
/// <param name="Clave">Clave del puesto en <see cref="PlantillaPlanPrincipiante"/> (= <c>RutinaEjercicios.Clave</c>).</param>
/// <param name="IdExterno">Id del ejercicio en free-exercise-db (nombre de su carpeta en <c>exercises/</c>), o null si no hay equivalente.</param>
public sealed record EquivalenciaCatalogo(string Clave, string? IdExterno);

/// <summary>
/// Tabla de equivalencias, versionada con el código, entre los ejercicios del generador de plan (en español) y el
/// catálogo de free-exercise-db (en inglés). Es la única fuente del vínculo <c>RutinaEjercicios.EjercicioId</c>: la
/// usan el generador de plan y el re-vínculo (<c>POST /api/admin/plan/vincular-catalogo</c>). Cada id está verificado
/// contra <c>dist/exercises.json</c> de https://github.com/yuhonas/free-exercise-db (todos tienen 2 imágenes); un test
/// lo controla contra una copia de la lista de ids del dataset.
/// </summary>
public static class EquivalenciasCatalogoPlan
{
    public const string Fuente = "free-exercise-db";

    public static IReadOnlyList<EquivalenciaCatalogo> Todas { get; } =
    [
        // Rutina A
        new("calentamiento-bici", "Bicycling_Stationary"),        // Bici fija (entrada en calor)
        new("prensa-piernas", "Leg_Press"),                       // Prensa de piernas
        new("press-pecho-maquina", "Leverage_Chest_Press"),       // Press de pecho en máquina
        new("jalon-pecho", "Wide-Grip_Lat_Pulldown"),             // Jalón al pecho
        new("puente-gluteos", "Butt_Lift_Bridge"),                // Puente de glúteos (sin peso al principio)
        new("press-hombros-mancuernas", "Seated_Dumbbell_Press"), // Press de hombros sentado con mancuernas
        new("plancha", "Plank"),                                  // Plancha
        new("caminata-inclinada-final", "Walking_Treadmill"),     // Caminata inclinada en cinta

        // Rutina B
        new("calentamiento-eliptico", "Elliptical_Trainer"),      // Elíptico (entrada en calor)
        new("sentadilla-goblet-cajon", "Goblet_Squat"),           // Sentadilla goblet a cajón
        new("remo-polea-sentado", "Seated_Cable_Rows"),           // Remo sentado en polea
        new("press-inclinado-mancuernas", "Incline_Dumbbell_Press"), // Press inclinado con mancuernas
        new("curl-femoral", "Seated_Leg_Curl"),                   // Curl femoral
        new("extension-cuadriceps", "Leg_Extensions"),            // Extensión de cuádriceps
        new("dead-bug", "Dead_Bug"),                              // Dead bug
        new("bici-final", "Bicycling_Stationary"),                // Bici fija

        // Cardio
        new("caminata-inclinada", "Walking_Treadmill")            // Caminata inclinada en cinta
    ];

    private static readonly Dictionary<string, EquivalenciaCatalogo> PorClave =
        Todas.ToDictionary(e => e.Clave, StringComparer.Ordinal);

    /// <summary>La equivalencia de <paramref name="clave"/>, o null si la clave no está en la tabla.</summary>
    public static EquivalenciaCatalogo? De(string clave) => PorClave.GetValueOrDefault(clave);

    /// <summary>Ids de free-exercise-db usados por la tabla, sin repetir.</summary>
    public static IReadOnlyList<string> IdsExternos { get; } =
        Todas.Where(e => e.IdExterno is not null).Select(e => e.IdExterno!).Distinct(StringComparer.Ordinal).ToList();
}
