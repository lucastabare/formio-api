using Formio.Domain.Calculos;
using Formio.Domain.Enums;

namespace Formio.Domain.UnitTests;

public sealed class CalculadoraMetabolicaTests
{
    [Fact]
    public void Calcula_Mifflin_TDEE_y_objetivos_para_hombre_con_obesidad()
    {
        var m = CalculadoraMetabolica.Calcular(new DatosMetabolicos(Sexo.Masculino, 38, 178, 105, NivelActividad.Ligero, 85, 0.5m));

        m.Imc.Should().Be(33.1m);
        m.TmbKcal.Should().Be(1978);
        m.TdeeKcal.Should().Be(2719);
        m.KcalObjetivo.Should().Be(2170);
        m.ProteinaObjetivoG.Should().Be(136, "con IMC ≥ 30 la referencia es el peso objetivo");
    }

    [Fact]
    public void El_deficit_se_topea_al_25_por_ciento_del_TDEE()
    {
        var m = CalculadoraMetabolica.Calcular(new DatosMetabolicos(Sexo.Femenino, 30, 165, 70, NivelActividad.Sedentario, 60, 1m));

        m.TmbKcal.Should().Be(1420);
        m.TdeeKcal.Should().Be(1704);
        m.KcalObjetivo.Should().Be(1280);
        m.ProteinaObjetivoG.Should().Be(112, "con IMC < 30 la referencia es el peso actual");
    }

    [Fact]
    public void Las_kcal_objetivo_nunca_superan_el_TDEE_aunque_el_piso_sea_mayor()
    {
        var m = CalculadoraMetabolica.Calcular(new DatosMetabolicos(Sexo.Femenino, 60, 150, 50, NivelActividad.Sedentario, null, 0.5m));

        m.KcalObjetivo.Should().Be(1170);
    }

    [Theory]
    [InlineData(17, "bajoPeso")]
    [InlineData(22, "normal")]
    [InlineData(27, "sobrepeso")]
    [InlineData(33, "obesidadI")]
    [InlineData(41, "obesidadIII")]
    public void Clasifica_el_IMC(decimal imc, string categoria) => CalculadoraMetabolica.CategoriaImc(imc).Should().Be(categoria);
}

public sealed class CalculadoraGrasaCorporalTests
{
    [Fact]
    public void Calcula_US_Navy_para_hombre() =>
        CalculadoraGrasaCorporal.UsNavy(Sexo.Masculino, 178, 110, 42, null).Should().BeApproximately(30.3m, 0.2m);

    [Fact]
    public void Calcula_US_Navy_para_mujer() =>
        CalculadoraGrasaCorporal.UsNavy(Sexo.Femenino, 165, 80, 33, 100).Should().BeApproximately(32.4m, 0.5m);

    [Fact]
    public void Mujer_sin_cadera_no_tiene_porcentaje() =>
        CalculadoraGrasaCorporal.UsNavy(Sexo.Femenino, 165, 80, 33, null).Should().BeNull();

    [Fact]
    public void Cintura_menor_que_cuello_no_tiene_porcentaje() =>
        CalculadoraGrasaCorporal.UsNavy(Sexo.Masculino, 178, 40, 42, null).Should().BeNull();
}

public sealed class AnalizadorPesosTests
{
    private static readonly DateOnly Dia = new(2026, 12, 1);

    [Fact]
    public void Toma_el_ultimo_pesaje_de_cada_dia()
    {
        var diarios = AnalizadorPesos.Diarios([
            (Dia.ToDateTime(new TimeOnly(8, 0)), 100m),
            (Dia.ToDateTime(new TimeOnly(20, 0)), 101m),
            (Dia.AddDays(1).ToDateTime(new TimeOnly(8, 0)), 99.5m)
        ]);

        diarios.Should().Equal(new PesoDiario(Dia, 101m), new PesoDiario(Dia.AddDays(1), 99.5m));
    }

    [Fact]
    public void Media_movil_de_7_dias_y_tendencia_semanal()
    {
        var diarios = Enumerable.Range(0, 14).Select(i => new PesoDiario(Dia.AddDays(i), 110m - (i * 0.1m))).ToList();

        AnalizadorPesos.MediaMovilEn(Dia.AddDays(6), diarios).Should().Be(109.7m);
        AnalizadorPesos.TendenciaSemanal(diarios).Should().Be(-0.7m);
    }

    [Fact]
    public void Sin_datos_de_la_semana_anterior_no_hay_tendencia() =>
        AnalizadorPesos.TendenciaSemanal([new PesoDiario(Dia, 100m)]).Should().BeNull();

    [Fact]
    public void Progreso_hacia_el_objetivo_se_limita_entre_0_y_100()
    {
        AnalizadorPesos.Progreso(110m, 100m, 90m).Should().Be(new ProgresoObjetivo(10m, 10m, 50m));
        AnalizadorPesos.Progreso(110m, 112m, 90m).ProgresoPct.Should().Be(0m);
        AnalizadorPesos.Progreso(110m, 88m, 90m).Should().Be(new ProgresoObjetivo(22m, 0m, 100m));
    }

    [Fact]
    public void Estima_la_fecha_del_objetivo_solo_si_esta_bajando() 
    {
        AnalizadorPesos.FechaEstimadaObjetivo(Dia, 5m, -0.5m).Should().Be(Dia.AddDays(70));
        AnalizadorPesos.FechaEstimadaObjetivo(Dia, 5m, 0.2m).Should().BeNull();
    }
}

public sealed class CalculadoraLogrosTests
{
    [Fact]
    public void Genera_un_logro_por_cada_kilo_nuevo_y_por_nuevo_minimo()
    {
        var logros = CalculadoraLogros.Evaluar(110m, 108.5m, 107.9m, mayorKgLogrado: 1);

        logros.Select(l => (l.Tipo, l.Valor)).Should().Equal((TipoLogro.KgBajado, 2m), (TipoLogro.NuevoMinimo, 107.9m));
    }

    [Fact]
    public void No_repite_kilos_ya_logrados_ni_premia_subidas()
    {
        CalculadoraLogros.Evaluar(110m, 107m, 107.5m, mayorKgLogrado: 2).Should().BeEmpty();
    }
}

public sealed class CalculadoraRachaTests
{
    private static readonly DateOnly Lunes = new(2026, 12, 14);
    private static readonly HashSet<DayOfWeek> DiasGym = [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday];

    private static bool Programado(DateOnly d) => DiasGym.Contains(d.DayOfWeek);

    [Fact]
    public void Hoy_sin_entrenar_todavia_no_corta_la_racha()
    {
        var hechas = new[] { Lunes, Lunes.AddDays(2), Lunes.AddDays(4) };

        CalculadoraRacha.Calcular(hechas, Programado, Lunes.AddDays(7)).Should().Be(new ResultadoRacha(3, Lunes.AddDays(4)));
    }

    [Fact]
    public void Un_dia_programado_sin_sesion_corta_la_racha()
    {
        var hechas = new[] { Lunes, Lunes.AddDays(4) };

        CalculadoraRacha.Calcular(hechas, Programado, Lunes.AddDays(5)).Actual.Should().Be(1);
    }

    [Fact]
    public void Entrenar_un_dia_no_programado_suma_sin_cortar()
    {
        var hechas = new[] { Lunes, Lunes.AddDays(1), Lunes.AddDays(2) };

        CalculadoraRacha.Calcular(hechas, Programado, Lunes.AddDays(2)).Actual.Should().Be(3);
    }
}
