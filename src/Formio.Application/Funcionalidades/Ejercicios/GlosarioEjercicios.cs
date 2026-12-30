using Formio.Domain.Gimnasio;

namespace Formio.Application.Funcionalidades.Ejercicios;

public static class GlosarioEjercicios
{
    private static readonly Dictionary<string, string> Musculos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["abdominals"] = "Abdominales",
        ["abductors"] = "Abductores",
        ["adductors"] = "Aductores",
        ["biceps"] = "Bíceps",
        ["calves"] = "Pantorrillas",
        ["chest"] = "Pecho",
        ["forearms"] = "Antebrazos",
        ["glutes"] = "Glúteos",
        ["hamstrings"] = "Isquiotibiales",
        ["lats"] = "Dorsales",
        ["lower back"] = "Zona lumbar",
        ["middle back"] = "Espalda media",
        ["neck"] = "Cuello",
        ["quadriceps"] = "Cuádriceps",
        ["shoulders"] = "Hombros",
        ["traps"] = "Trapecios",
        ["triceps"] = "Tríceps"
    };

    private static readonly Dictionary<string, string> Equipos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["body only"] = "Peso corporal",
        ["machine"] = "Máquina",
        ["other"] = "Otro",
        ["foam roll"] = "Rodillo de espuma",
        ["kettlebells"] = "Pesa rusa",
        ["dumbbell"] = "Mancuernas",
        ["cable"] = "Polea",
        ["barbell"] = "Barra",
        ["bands"] = "Bandas elásticas",
        ["medicine ball"] = "Pelota medicinal",
        ["exercise ball"] = "Pelota suiza",
        ["e-z curl bar"] = "Barra Z"
    };

    /// <summary>Nombre en español del plan para cada ejercicio del catálogo que usa (según la tabla de equivalencias).</summary>
    private static readonly Dictionary<string, string> NombresPlan = PlantillaPlanPrincipiante.Rutinas
        .SelectMany(r => r.Puestos)
        .Select(p => (IdExterno: EquivalenciasCatalogoPlan.De(p.Clave)?.IdExterno, Nombre: p.Nombre.Replace(" (entrada en calor)", string.Empty)))
        .Where(x => x.IdExterno is not null)
        .GroupBy(x => x.IdExterno!, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First().Nombre, StringComparer.OrdinalIgnoreCase);

    public static string? Musculo(string? valor) => Traducir(Musculos, valor);

    public static string? Equipamiento(string? valor) => Traducir(Equipos, valor);

    public static string? NombrePlan(string idExterno) => NombresPlan.GetValueOrDefault(idExterno);

    private static string? Traducir(Dictionary<string, string> diccionario, string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : diccionario.GetValueOrDefault(valor.Trim(), valor.Trim());
}
