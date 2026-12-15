using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.UnitTests;

public sealed class CalendarioPlanTests
{
    private static readonly DateOnly Inicio = new(2026, 12, 14);
    private static readonly DayOfWeek[] DiasGym = [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday];

    [Fact]
    public void El_inicio_de_prueba_es_lunes() => Inicio.DayOfWeek.Should().Be(DayOfWeek.Monday);

    [Theory]
    [InlineData(0, "A")]
    [InlineData(2, "B")]
    [InlineData(4, "A")]
    [InlineData(7, "B")]
    [InlineData(9, "A")]
    public void Alterna_rutinas_A_y_B(int dias, string codigo)
    {
        var dia = CalendarioPlan.Resolver(Inicio.AddDays(dias), Inicio, DiasGym, DayOfWeek.Saturday);

        dia.Tipo.Should().Be(TipoDia.Fuerza);
        dia.CodigoRutina.Should().Be(codigo);
    }

    [Fact]
    public void El_dia_de_cardio_empieza_en_el_mes_2()
    {
        CalendarioPlan.Resolver(Inicio.AddDays(5), Inicio, DiasGym, DayOfWeek.Saturday).Tipo.Should().Be(TipoDia.Descanso);

        var semana5 = CalendarioPlan.Resolver(Inicio.AddDays(33), Inicio, DiasGym, DayOfWeek.Saturday);
        semana5.Tipo.Should().Be(TipoDia.Cardio);
        semana5.Semana.Should().Be(5);
    }

    [Fact]
    public void Antes_del_inicio_es_descanso() =>
        CalendarioPlan.Resolver(Inicio.AddDays(-2), Inicio, DiasGym, null).Tipo.Should().Be(TipoDia.Descanso);
}

public sealed class ProgresionPlanTests
{
    [Theory]
    [InlineData(1, FasePlan.Tecnica)]
    [InlineData(2, FasePlan.Tecnica)]
    [InlineData(3, FasePlan.Progresion)]
    [InlineData(8, FasePlan.Progresion)]
    [InlineData(9, FasePlan.Consolidacion)]
    public void Fases_por_semana(int semana, FasePlan fase) => ProgresionPlan.Fase(semana).Should().Be(fase);

    [Fact]
    public void En_tecnica_no_se_sube_carga()
    {
        var p = ProgresionPlan.Prescribir(TipoEjercicioPlan.Fuerza, 1, null, false);

        p.Should().BeEquivalentTo(new { Series = 2, RepsMin = 12, RepsMax = 15, PermiteSubirCarga = false });
    }

    [Fact]
    public void El_cardio_final_crece_pero_la_entrada_en_calor_no()
    {
        ProgresionPlan.Prescribir(TipoEjercicioPlan.Cardio, 10, 10, false).DuracionMin.Should().Be(20);
        ProgresionPlan.Prescribir(TipoEjercicioPlan.Cardio, 10, 8, true).DuracionMin.Should().Be(8);
    }

    [Fact]
    public void La_plantilla_no_tiene_impacto_y_tiene_A_B_y_cardio()
    {
        PlantillaPlanPrincipiante.Rutinas.Select(r => r.Codigo).Should().Equal("A", "B", "Cardio");
        var nombres = PlantillaPlanPrincipiante.Rutinas.SelectMany(r => r.Puestos).Select(p => p.Nombre.ToLowerInvariant()).ToList();
        nombres.Should().NotContain(n => n.Contains("correr") || n.Contains("salto") || n.Contains("burpee"));
        PlantillaPlanPrincipiante.Rutinas.SelectMany(r => r.Puestos).Select(p => p.Clave).Should().OnlyHaveUniqueItems();
    }
}

public sealed class CalculadoraCargaTests
{
    private static readonly Prescripcion Progresion = ProgresionPlan.Prescribir(TipoEjercicioPlan.Fuerza, 4, null, false);

    [Fact]
    public void Sube_la_carga_si_completo_todas_las_reps()
    {
        SerieAnterior[] series = [new(40, 12), new(40, 12), new(40, 12)];

        CalculadoraCarga.Sugerir(Progresion, series, 2.5m).Should().Be(42.5m);
    }

    [Fact]
    public void Mantiene_la_carga_si_no_completo()
    {
        SerieAnterior[] series = [new(40, 12), new(40, 10), new(40, 9)];

        CalculadoraCarga.Sugerir(Progresion, series, 2.5m).Should().Be(40m);
    }

    [Fact]
    public void En_tecnica_mantiene_y_sin_historial_no_sugiere()
    {
        var tecnica = ProgresionPlan.Prescribir(TipoEjercicioPlan.Fuerza, 1, null, false);

        CalculadoraCarga.Sugerir(tecnica, [new(20, 15), new(20, 15)], 5m).Should().Be(20m);
        CalculadoraCarga.Sugerir(Progresion, [], 5m).Should().BeNull();
    }
}
