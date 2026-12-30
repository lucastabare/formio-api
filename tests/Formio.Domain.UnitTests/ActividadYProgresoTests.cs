using Formio.Domain.Calculos;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.UnitTests;

public sealed class CalculadoraGastoTests
{
    [Fact]
    public void Ecuacion_ACSM_de_caminata()
    {
        // 3 km/h = 50 m/min; 0 %: VO2 = 5 + 3,5 = 8,5 ml/kg/min; 100 kg → 8,5 · 100 / 1000 · 5 = 4,25 kcal/min.
        CalculadoraGasto.KcalPorMinutoCaminata(3.0m, 0m, 100m).Should().Be(4.25m);
        CalculadoraGasto.KcalCaminata(15, 3.0m, 0m, 100m).Should().Be(63.8m);

        // 3,5 km/h y 2 %: VO2 = 5,833 + 1,8 · 58,333 · 0,02 + 3,5 = 11,433; 90 kg → 5,145 kcal/min.
        CalculadoraGasto.KcalPorMinutoCaminata(3.5m, 2m, 90m).Should().BeApproximately(5.145m, 0.0001m);
        CalculadoraGasto.KcalCaminata(25, 3.5m, 2m, 90m).Should().Be(128.6m);
    }

    [Fact]
    public void La_inclinacion_suma_gasto()
    {
        CalculadoraGasto.KcalCaminata(30, 4.0m, 3m, 100m).Should().BeGreaterThan(CalculadoraGasto.KcalCaminata(30, 4.0m, 0m, 100m));
    }

    [Theory]
    [InlineData("A", 60, 350)]
    [InlineData("B", 30, 175)]
    [InlineData("Cardio", 60, 500)]
    [InlineData("A", 300, 1050)]
    public void Gym_por_MET_con_tope_de_180_minutos(string codigo, int minutos, int esperado)
    {
        CalculadoraGasto.KcalSesionGym(codigo, 100m, minutos).Should().Be(esperado);
    }
}

public sealed class PlanCintaTests
{
    private static readonly DateOnly Lunes = new(2026, 12, 14);

    private static (DateOnly, int)[] Semana(DateOnly lunes, int dias, int minutos) =>
        Enumerable.Range(0, dias).Select(i => (lunes.AddDays(i), minutos)).ToArray();

    [Fact]
    public void Sin_sesiones_arranca_en_la_semana_1_nivel_1()
    {
        var estado = PlanCinta.Calcular([], Lunes.AddDays(2));

        estado.SemanaActual.Should().BeEquivalentTo(new { Inicio = Lunes, Numero = 1, Nivel = 1, DiasCompletos = 0 });
        estado.Objetivo.Should().Be(new ObjetivoCinta(1, 15, 3.0m, 3.0m, 0m, 0m));
    }

    [Fact]
    public void Tres_dias_completos_suben_de_nivel_la_semana_siguiente()
    {
        var estado = PlanCinta.Calcular(Semana(Lunes.AddDays(-7), 3, 15), Lunes);

        estado.SemanaActual.Should().BeEquivalentTo(new { Inicio = Lunes, Numero = 2, Nivel = 2 });
        estado.Objetivo.Should().Be(new ObjetivoCinta(2, 20, 3.2m, 3.2m, 1m, 1m));
    }

    [Fact]
    public void Con_menos_de_3_dias_o_sin_llegar_a_los_minutos_se_repite()
    {
        PlanCinta.Calcular(Semana(Lunes.AddDays(-7), 2, 15), Lunes).SemanaActual.Nivel.Should().Be(1);
        PlanCinta.Calcular(Semana(Lunes.AddDays(-7), 5, 10), Lunes).SemanaActual.Nivel.Should().Be(1, "10 min no completan los 15 del nivel 1");
    }

    [Fact]
    public void Dos_sesiones_el_mismo_dia_suman_minutos()
    {
        var sesiones = Semana(Lunes.AddDays(-7), 3, 8).Concat(Semana(Lunes.AddDays(-7), 3, 7)).ToArray();

        PlanCinta.Calcular(sesiones, Lunes).SemanaActual.Nivel.Should().Be(2);
    }

    [Fact]
    public void Desde_la_semana_4_queda_en_el_nivel_4_con_rangos()
    {
        var inicio = Lunes.AddDays(-35);
        var sesiones = Semana(inicio, 3, 15)
            .Concat(Semana(inicio.AddDays(7), 3, 20))
            .Concat(Semana(inicio.AddDays(14), 3, 25))
            .Concat(Semana(inicio.AddDays(21), 3, 30))
            .Concat(Semana(inicio.AddDays(28), 3, 30))
            .ToArray();

        var estado = PlanCinta.Calcular(sesiones, Lunes);

        estado.Semanas.Select(s => s.Nivel).Should().Equal(1, 2, 3, 4, 4, 4);
        estado.SemanaActual.Numero.Should().Be(6);
        estado.Objetivo.Should().Be(new ObjetivoCinta(4, 30, 3.5m, 4.0m, 2m, 3m));
        estado.Objetivo.VelocidadMaxKmh.Should().BeLessThanOrEqualTo(PlanCinta.VelocidadMaximaKmh);
    }

    [Fact]
    public void Una_semana_incompleta_en_el_medio_frena_la_progresion()
    {
        var inicio = Lunes.AddDays(-21);
        var sesiones = Semana(inicio, 3, 15).Concat(Semana(inicio.AddDays(7), 1, 20)).Concat(Semana(inicio.AddDays(14), 3, 20)).ToArray();

        PlanCinta.Calcular(sesiones, Lunes).Semanas.Select(s => s.Nivel).Should().Equal(1, 2, 2, 3);
    }
}

public sealed class RitmoYPesoInicialTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 14);
    private static readonly DateTime Ahora = new(2026, 12, 14, 9, 0, 0);

    [Fact]
    public void Ritmo_semanal_por_regresion_de_las_ultimas_4_semanas()
    {
        var diarios = Enumerable.Range(0, 28).Select(i => new PesoDiario(Hoy.AddDays(-27 + i), 110m - 0.1m * i)).ToList();

        AnalizadorPesos.RitmoSemanal(diarios, Hoy).Should().Be(-0.7m);
    }

    [Fact]
    public void Ritmo_ignora_lo_anterior_a_las_4_semanas_y_pide_al_menos_7_dias()
    {
        var viejo = new PesoDiario(Hoy.AddDays(-60), 130m);
        AnalizadorPesos.RitmoSemanal([viejo, new(Hoy.AddDays(-14), 105m), new(Hoy, 104m)], Hoy).Should().Be(-0.5m);
        AnalizadorPesos.RitmoSemanal([new(Hoy.AddDays(-3), 105m), new(Hoy, 104m)], Hoy).Should().BeNull();
        AnalizadorPesos.RitmoSemanal([new(Hoy, 104m)], Hoy).Should().BeNull();
    }

    [Fact]
    public void Fecha_estimada_solo_si_baja()
    {
        AnalizadorPesos.FechaEstimadaObjetivo(Hoy, 7m, -0.7m).Should().Be(Hoy.AddDays(70));
        AnalizadorPesos.FechaEstimadaObjetivo(Hoy, 7m, 0.2m).Should().BeNull();
    }

    [Fact]
    public void El_peso_inicial_manual_manda_sobre_el_primer_pesaje_hasta_que_se_borra()
    {
        var perfil = PerfilCompleto();
        perfil.ActualizarPesos(105, 108, 104, Ahora, Hoy.AddDays(-30));
        perfil.Should().BeEquivalentTo(new { PesoInicialKg = 108m, FechaPesoInicial = (DateOnly?)Hoy.AddDays(-30), KgBajados = 3m });

        perfil.DefinirPesoInicial(112.346m, new DateOnly(2026, 9, 1));
        perfil.Eventos.Should().ContainSingle().Which.Should().BeOfType<PerfilActualizadoEvent>();
        perfil.ActualizarPesos(105, 108, 104, Ahora, Hoy.AddDays(-30));
        perfil.Should().BeEquivalentTo(new
        {
            PesoInicialManualKg = 112.35m,
            PesoInicialKg = 112.35m,
            FechaPesoInicial = (DateOnly?)new DateOnly(2026, 9, 1),
            KgBajados = 7.35m
        });

        perfil.DefinirPesoInicial(null, new DateOnly(2026, 9, 1));
        perfil.ActualizarPesos(105, 108, 104, Ahora, Hoy.AddDays(-30));
        perfil.Should().BeEquivalentTo(new { PesoInicialManualKg = (decimal?)null, FechaPesoInicialManual = (DateOnly?)null, PesoInicialKg = 108m });
    }

    [Fact]
    public void La_daily_tiene_defaults_y_se_conserva_si_no_viene()
    {
        var perfil = PerfilCompleto();
        perfil.Should().BeEquivalentTo(new { HoraDaily = new TimeOnly(9, 30), TieneCinta = true });
        perfil.DiasDaily.Should().Equal(DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        perfil.EsDiaDaily(Hoy).Should().BeTrue();
        perfil.EsDiaDaily(Hoy.AddDays(-1)).Should().BeFalse("domingo");

        perfil.Actualizar(Datos(new TimeOnly(10, 0), [DayOfWeek.Tuesday], false));
        perfil.Should().BeEquivalentTo(new { HoraDaily = new TimeOnly(10, 0), TieneCinta = false });
        perfil.EsDiaDaily(Hoy.AddDays(1)).Should().BeFalse("sin cinta no hay daily que recordar");

        perfil.Actualizar(Datos(null, null, null));
        perfil.Should().BeEquivalentTo(new { HoraDaily = new TimeOnly(10, 0), DiasDailyTexto = "2", TieneCinta = false });
    }

    [Fact]
    public void Registrar_una_sesion_de_cinta_calcula_kcal_y_publica_el_evento()
    {
        var sesion = SesionCinta.Registrar(Ahora, 15, 3.04m, 0m, 100m, " ", Ahora.AddHours(3));

        sesion.Should().BeEquivalentTo(new { Fecha = Hoy, VelocidadKmh = 3.0m, KcalEstimadas = 63.8m, Nota = (string?)null });
        sesion.Eventos.Should().ContainSingle().Which.Should().Be(new CintaRegistradaEvent(sesion.Id, Hoy, 63.8m));
    }

    [Fact]
    public void Resumen_diario_guarda_lo_quemado()
    {
        var resumen = ResumenDiario.Crear(Guid.NewGuid(), Hoy);
        resumen.ActualizarActividad(63.84m, 350m, Ahora);

        resumen.Should().BeEquivalentTo(new { KcalQuemadasCinta = 63.84m, KcalQuemadasGym = 350m, KcalQuemadas = 413.84m });
    }

    private static DatosPerfil Datos(TimeOnly? horaDaily, IReadOnlyCollection<DayOfWeek>? diasDaily, bool? tieneCinta) =>
        new(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m, [DayOfWeek.Monday], new TimeOnly(19, 0), null, new TimeOnly(10, 0),
            horaDaily, diasDaily, tieneCinta);

    private static Perfil PerfilCompleto()
    {
        var perfil = Perfil.Crear(Guid.NewGuid());
        perfil.Actualizar(Datos(null, null, null));
        perfil.LimpiarEventos();
        return perfil;
    }
}
