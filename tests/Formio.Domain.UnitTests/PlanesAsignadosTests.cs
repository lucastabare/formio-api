using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.UnitTests;

public sealed class ArbolPlanTests
{
    private static readonly Guid Press = Guid.NewGuid();

    private static EjercicioArbol Ej(int series = 3, int? min = 10, int? max = 12, int descanso = 90) =>
        new(null, Press, series, min, max, null, null, descanso, null);

    private static SemanaArbol Semana(params RutinaArbol[] rutinas) => new(rutinas);

    private static RutinaArbol Rutina(string letra, params EjercicioArbol[] ejercicios) => new(null, letra, $"Rutina {letra}", DiaSemana.Lunes, ejercicios);

    [Fact]
    public void Un_arbol_valido_no_tiene_errores() =>
        ArbolPlan.Validar([Semana(Rutina("A", Ej()))]).Should().BeEmpty();

    [Fact]
    public void Necesita_al_menos_una_semana_con_una_rutina_con_un_ejercicio()
    {
        ArbolPlan.Validar([]).Should().ContainSingle(e => e.Campo == "semanas");
        ArbolPlan.Validar([Semana()]).Should().ContainSingle(e => e.Campo == "semanas[0].rutinas");
        ArbolPlan.Validar([Semana(Rutina("A"))]).Should().ContainSingle(e => e.Campo == "semanas[0].rutinas[0].ejercicios");
    }

    [Theory]
    [InlineData(0, 10, 12, 90, "series")]
    [InlineData(11, 10, 12, 90, "series")]
    [InlineData(3, 0, 12, 90, "repsMin")]
    [InlineData(3, 10, 101, 90, "repsMax")]
    [InlineData(3, 12, 10, 90, "repsMax")]
    [InlineData(3, 10, 12, -1, "descansoSeg")]
    [InlineData(3, 10, 12, 601, "descansoSeg")]
    public void Valida_los_limites_de_cada_ejercicio(int series, int min, int max, int descanso, string campo) =>
        ArbolPlan.Validar([Semana(Rutina("A", Ej(series, min, max, descanso)))])
            .Should().Contain(e => e.Campo == $"semanas[0].rutinas[0].ejercicios[0].{campo}");

    [Fact]
    public void Los_limites_son_inclusivos() =>
        ArbolPlan.Validar([Semana(Rutina("A", Ej(1, 1, 100, 0), Ej(10, 100, 100, 600)))]).Should().BeEmpty();

    [Fact]
    public void Pide_una_sola_forma_reps_minutos_o_segundos()
    {
        var ambas = new EjercicioArbol(null, Press, 3, 10, 12, 20, null, 60, null);
        ArbolPlan.Validar([Semana(Rutina("A", ambas))]).Should().Contain(e => e.Campo.EndsWith("repsMin"));
        var ninguna = new EjercicioArbol(null, Press, 3, null, null, null, null, 60, null);
        ArbolPlan.Validar([Semana(Rutina("A", ninguna))]).Should().Contain(e => e.Campo.EndsWith("repsMin"));
    }

    [Fact]
    public void No_repite_la_letra_en_una_semana() =>
        ArbolPlan.Validar([Semana(Rutina("A", Ej()), Rutina("a", Ej()))]).Should().ContainSingle(e => e.Campo == "semanas[0].rutinas[1].letra");

    [Fact]
    public void Duplicar_semana_agrega_una_copia_sin_ids_al_final_o_despues_de_la_elegida()
    {
        var conId = new RutinaArbol(Guid.NewGuid(), "A", "Uno", null, [Ej() with { Id = Guid.NewGuid() }]);
        var semanas = new[] { Semana(conId), Semana(Rutina("B", Ej())) };

        var alFinal = ArbolPlan.DuplicarSemana(semanas, 1);
        alFinal.Should().HaveCount(3);
        alFinal[2].Rutinas[0].Nombre.Should().Be("Uno");
        alFinal[2].Rutinas[0].Id.Should().BeNull();
        alFinal[2].Rutinas[0].Ejercicios[0].Id.Should().BeNull();

        var despues = ArbolPlan.DuplicarSemana(semanas, 1, despuesDe: 1);
        despues[1].Rutinas[0].Nombre.Should().Be("Uno");
        despues[2].Rutinas[0].Letra.Should().Be("B");
    }

    [Fact]
    public void Duplicar_rutina_la_pone_a_continuacion_con_la_siguiente_letra_libre()
    {
        var semanas = new[] { Semana(Rutina("A", Ej()), Rutina("B", Ej())) };
        var resultado = ArbolPlan.DuplicarRutina(semanas, 1, 0);
        resultado[0].Rutinas.Select(r => r.Letra).Should().Equal("A", "C", "B");
        resultado[0].Rutinas[1].Id.Should().BeNull();
    }
}

public sealed class PlanAsignadoTests
{
    private static readonly DateOnly Lunes = new(2026, 12, 14);
    private static readonly DayOfWeek[] DiasGym = [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday];
    private static readonly Guid Press = Guid.NewGuid();
    private static readonly Guid Bici = Guid.NewGuid();

    private static RutinaArbol Rutina(string letra, DiaSemana? dia, params EjercicioArbol[] ejercicios) =>
        new(null, letra, $"Rutina {letra}", dia, ejercicios);

    private static EjercicioArbol Fuerza(int series = 3) => new(null, Press, series, 10, 12, null, null, 90, "Bajá lento");

    private static EjercicioArbol Cardio() => new(null, Bici, 1, null, null, 25, null, 0, null);

    private static PlanEntrenamiento Asignar(params SemanaArbol[] semanas) =>
        PlanEntrenamiento.Asignar(Guid.NewGuid(), Guid.NewGuid(), "Plan", null, semanas, Lunes, Guid.NewGuid(),
            id => id == Press ? "Press" : "Bici", new DateTime(2026, 12, 10));

    [Fact]
    public void La_semana_vigente_cuenta_desde_el_inicio_y_despues_de_la_ultima_repite_la_ultima()
    {
        var plan = Asignar(new SemanaArbol([Rutina("A", null, Fuerza())]), new SemanaArbol([Rutina("A", null, Fuerza(4))]));

        plan.SemanaVigente(Lunes.AddDays(-1)).Should().Be(0);
        plan.SemanaVigente(Lunes).Should().Be(1);
        plan.SemanaVigente(Lunes.AddDays(6)).Should().Be(1);
        plan.SemanaVigente(Lunes.AddDays(7)).Should().Be(2);
        plan.EstaTerminado(Lunes.AddDays(13)).Should().BeFalse();
        plan.SemanaVigente(Lunes.AddDays(30)).Should().Be(2);
        plan.EstaTerminado(Lunes.AddDays(14)).Should().BeTrue();
        plan.ResolverDia(Lunes.AddDays(28), DiasGym, null).Rutina!.Ejercicios[0].Series.Should().Be(4);
    }

    [Fact]
    public void Antes_del_inicio_es_descanso() =>
        Asignar(new SemanaArbol([Rutina("A", null, Fuerza())])).ResolverDia(Lunes.AddDays(-7), DiasGym, null).Tipo.Should().Be(TipoDia.Descanso);

    [Fact]
    public void Agenda_por_dia_sugerido_y_las_demas_en_los_dias_de_gym_libres()
    {
        var plan = Asignar(new SemanaArbol([
            Rutina("A", null, Fuerza()),
            Rutina("B", DiaSemana.Lunes, Fuerza()),
            Rutina("C", null, Cardio()),
            Rutina("D", DiaSemana.Lunes, Fuerza())]));

        var agenda = plan.Agenda(1, DiasGym);
        agenda[DayOfWeek.Monday].Codigo.Should().Be("B");
        agenda[DayOfWeek.Wednesday].Codigo.Should().Be("A");
        agenda[DayOfWeek.Friday].Codigo.Should().Be("C");
        agenda.Values.Should().NotContain(r => r.Codigo == "D", "no quedan días libres para la cuarta");

        plan.ResolverDia(Lunes.AddDays(4), DiasGym, null).Tipo.Should().Be(TipoDia.Cardio);
        plan.ResolverDia(Lunes.AddDays(1), DiasGym, null).Tipo.Should().Be(TipoDia.Descanso);
        plan.Rutina("D", Lunes)!.Codigo.Should().Be("D", "se puede entrenar igual eligiéndola");
    }

    [Fact]
    public void La_prescripcion_explicita_reemplaza_a_la_progresion()
    {
        var plan = Asignar(new SemanaArbol([Rutina("A", null, Fuerza(5), Cardio())]));
        var ejercicios = plan.RutinasDeSemana(1)[0].Ejercicios;

        var fuerza = ejercicios[0].Prescribir(1);
        fuerza.Should().Be(new Prescripcion(5, 10, 12, null, null, 90, true, "Bajá lento"));
        ejercicios[0].Clave.Should().Be(RutinaEjercicio.ClaveDe(Press));
        ejercicios[0].Nombre.Should().Be("Press");
        ejercicios[1].Prescribir(1).DuracionMin.Should().Be(25);
        ejercicios[1].Tipo.Should().Be(TipoEjercicioPlan.Cardio);
    }

    [Fact]
    public void Editar_conserva_ids_borra_lo_que_sale_y_archiva_la_rutina_con_sesiones()
    {
        var plan = Asignar(new SemanaArbol([Rutina("A", null, Fuerza()), Rutina("B", null, Fuerza()), Rutina("C", null, Fuerza())]));
        var semana = plan.Arbol()[0];
        var a = semana.Rutinas[0];
        var b = semana.Rutinas[1];
        var c = semana.Rutinas[2];

        var editada = a with { Nombre = "Empuje", Ejercicios = [a.Ejercicios[0] with { Series = 6 }, Cardio()] };
        plan.ReemplazarArbol([new([editada]), new([Rutina("A", null, Fuerza())])], _ => "X", id => id == b.Id, DateTime.UtcNow);

        plan.CantidadSemanas.Should().Be(2);
        var rutinaA = plan.Rutinas.Single(r => r.Id == a.Id);
        rutinaA.Nombre.Should().Be("Empuje");
        rutinaA.Ejercicios.Should().HaveCount(2);
        rutinaA.Ejercicios.Single(e => e.Id == a.Ejercicios[0].Id).Series.Should().Be(6);
        plan.Rutinas.Single(r => r.Id == b.Id).Archivada.Should().BeTrue();
        plan.Rutinas.Should().NotContain(r => r.Id == c.Id);
        plan.RutinasDeSemana(1).Should().ContainSingle();
        plan.Arbol().Select(s => s.Rutinas.Count).Should().Equal(1, 1);
    }

    [Fact]
    public void Cerrar_saca_el_plan_de_activo_y_guarda_la_fecha()
    {
        var plan = Asignar(new SemanaArbol([Rutina("A", null, Fuerza())]));
        plan.Cerrar(Lunes.AddDays(20));
        plan.Activo.Should().BeFalse();
        plan.FechaFin.Should().Be(Lunes.AddDays(20));
    }

    [Fact]
    public void El_plan_generado_sigue_igual()
    {
        var plan = PlanEntrenamiento.Generar(Lunes, PlantillaPlanPrincipiante.Rutinas, _ => null, DateTime.UtcNow);
        plan.Origen.Should().Be(OrigenPlan.Generado);
        plan.EstaTerminado(Lunes.AddDays(500)).Should().BeFalse();
        plan.SemanaVigente(Lunes.AddDays(100)).Should().Be(15);
        plan.ResolverDia(Lunes, DiasGym, DayOfWeek.Saturday).Rutina!.Codigo.Should().Be(PlantillaPlanPrincipiante.CodigoA);
        plan.ResolverDia(Lunes.AddDays(2), DiasGym, DayOfWeek.Saturday).Rutina!.Codigo.Should().Be(PlantillaPlanPrincipiante.CodigoB);
        plan.ResolverDia(Lunes.AddDays(1), DiasGym, DayOfWeek.Saturday).Tipo.Should().Be(TipoDia.Descanso);
    }
}

public sealed class PlantillaInicialBajoImpactoTests
{
    private static readonly Dictionary<string, Guid> Ids = new();

    private static Guid? Id(string clave)
    {
        if (!Ids.TryGetValue(clave, out var id))
        {
            Ids[clave] = id = Guid.NewGuid();
        }

        return id;
    }

    [Fact]
    public void Tiene_12_semanas_validas_con_cardio_desde_la_5()
    {
        var semanas = PlantillaInicialBajoImpacto.Construir(Id)!;
        semanas.Should().HaveCount(PlantillaInicialBajoImpacto.Semanas);
        ArbolPlan.Validar(semanas).Should().BeEmpty();
        semanas[0].Rutinas.Select(r => r.Letra).Should().Equal("A", "B", "C");
        semanas[4].Rutinas.Select(r => r.Letra).Should().Equal("A", "B", "C", "D");
        semanas[4].Rutinas[3].DiaSugerido.Should().Be(DiaSemana.Sabado);
    }

    [Fact]
    public void Pasa_la_progresion_del_generador_a_cada_semana()
    {
        var semanas = PlantillaInicialBajoImpacto.Construir(Id)!;
        var tecnica = semanas[0].Rutinas[0].Ejercicios.First(e => e.RepsMin is not null);
        var progresion = semanas[2].Rutinas[0].Ejercicios.First(e => e.RepsMin is not null);
        tecnica.Series.Should().Be(2);
        tecnica.RepsMax.Should().Be(15);
        progresion.Series.Should().Be(3);
        progresion.RepsMax.Should().Be(12);
    }

    [Fact]
    public void Sin_algun_ejercicio_del_catalogo_no_se_construye() =>
        PlantillaInicialBajoImpacto.Construir(_ => null).Should().BeNull();
}
