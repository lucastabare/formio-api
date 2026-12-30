using Formio.Domain.Entidades;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.UnitTests;

public sealed class EquivalenciasCatalogoPlanTests
{
    /// <summary>Id → cantidad de imágenes, de la copia de dist/exercises.json en Datos/.</summary>
    private static readonly Dictionary<string, int> Dataset = File
        .ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Datos", "free-exercise-db-ids.txt"))
        .Where(l => l.Length > 0 && !l.StartsWith('#'))
        .Select(l => l.Split('\t'))
        .ToDictionary(c => c[0], c => int.Parse(c[1]), StringComparer.Ordinal);

    private static readonly IReadOnlyList<PuestoPlantilla> Puestos =
        PlantillaPlanPrincipiante.Rutinas.SelectMany(r => r.Puestos).ToList();

    [Fact]
    public void La_copia_del_dataset_esta_completa() => Dataset.Should().HaveCountGreaterThan(800);

    [Fact]
    public void Todos_los_ejercicios_del_generador_tienen_un_id_de_catalogo_valido()
    {
        foreach (var puesto in Puestos)
        {
            var equivalencia = EquivalenciasCatalogoPlan.De(puesto.Clave);
            equivalencia.Should().NotBeNull($"'{puesto.Nombre}' ({puesto.Clave}) tiene que estar en la tabla de equivalencias");
            equivalencia!.IdExterno.Should().NotBeNull($"'{puesto.Nombre}' tiene equivalente en free-exercise-db");
            Dataset.Should().ContainKey(equivalencia.IdExterno!, $"el id de '{puesto.Nombre}' tiene que existir en free-exercise-db");
            Dataset[equivalencia.IdExterno!].Should().Be(2, $"'{puesto.Nombre}' tiene que tener sus 2 imágenes");
        }
    }

    [Fact]
    public void La_tabla_no_tiene_claves_repetidas_ni_que_no_usa_el_generador()
    {
        var claves = EquivalenciasCatalogoPlan.Todas.Select(e => e.Clave).ToList();
        claves.Should().OnlyHaveUniqueItems();
        claves.Should().BeEquivalentTo(Puestos.Select(p => p.Clave).Distinct());
    }

    [Theory]
    [InlineData("press-pecho-maquina", "Leverage_Chest_Press")]
    [InlineData("jalon-pecho", "Wide-Grip_Lat_Pulldown")]
    [InlineData("prensa-piernas", "Leg_Press")]
    [InlineData("dead-bug", "Dead_Bug")]
    [InlineData("plancha", "Plank")]
    [InlineData("caminata-inclinada", "Walking_Treadmill")]
    [InlineData("calentamiento-eliptico", "Elliptical_Trainer")]
    [InlineData("calentamiento-bici", "Bicycling_Stationary")]
    public void Equivalencias_principales(string clave, string idExterno) =>
        EquivalenciasCatalogoPlan.De(clave)!.IdExterno.Should().Be(idExterno);

    [Fact]
    public void Vincular_un_puesto_es_idempotente()
    {
        var plan = PlanEntrenamiento.Generar(new DateOnly(2026, 12, 14), PlantillaPlanPrincipiante.Rutinas, _ => null, DateTime.UtcNow);
        var puesto = plan.Rutinas[0].Ejercicios[1];
        var id = Guid.NewGuid();

        puesto.VincularEjercicio(id).Should().BeTrue();
        puesto.VincularEjercicio(id).Should().BeFalse();
        puesto.EjercicioId.Should().Be(id);
    }
}
