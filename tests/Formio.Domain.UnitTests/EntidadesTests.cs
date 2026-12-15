using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.UnitTests;

public sealed class EntidadesTests
{
    private static readonly DateTime Ahora = new(2026, 12, 14, 9, 0, 0);

    [Fact]
    public void Registrar_un_pesaje_publica_PesoRegistradoEvent()
    {
        var pesaje = Pesaje.Registrar(Ahora, 104.456m, " ");

        pesaje.PesoKg.Should().Be(104.46m);
        pesaje.Nota.Should().BeNull();
        pesaje.Eventos.Should().ContainSingle().Which.Should().Be(new PesoRegistradoEvent(pesaje.Id, new DateOnly(2026, 12, 14), 104.46m));
    }

    [Fact]
    public void Actualizar_el_perfil_publica_el_evento_y_recalcular_completa_los_calculados()
    {
        var perfil = Perfil.Crear(Guid.NewGuid());
        perfil.Actualizar(new DatosPerfil(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DayOfWeek.Friday, DayOfWeek.Monday], new TimeOnly(19, 0), DayOfWeek.Saturday, new TimeOnly(10, 0)));

        perfil.Eventos.Should().ContainSingle().Which.Should().BeOfType<PerfilActualizadoEvent>();
        perfil.DiasGym.Should().Equal(DayOfWeek.Monday, DayOfWeek.Friday);

        perfil.ActualizarPesos(105, 110, 104, Ahora);
        perfil.KcalObjetivo.Should().Be(2170);
        perfil.KgBajados.Should().Be(5);
        perfil.ProgresoObjetivoPct.Should().Be(20);
    }

    [Fact]
    public void Perfil_incompleto_no_calcula_metabolismo()
    {
        var perfil = Perfil.Crear(Guid.NewGuid());
        perfil.ActualizarPesos(100, 100, 100, Ahora);

        perfil.TmbKcal.Should().BeNull();
        perfil.Imc.Should().BeNull();
    }

    [Fact]
    public void Comida_suma_totales_y_publica_eventos()
    {
        var comida = Comida.Crear(new DateOnly(2026, 12, 14), TipoComida.Almuerzo, null, null,
            [new DatosItem(null, "Arroz", 180, new Nutrientes(234, 4.9m, 50.4m, 0.5m), OrigenItem.Manual)]);
        var item = comida.AgregarItem(new DatosItem(null, "Pollo", 150, new Nutrientes(247.5m, 46.5m, 0, 5.4m), OrigenItem.Manual));

        comida.KcalTotal.Should().Be(482);
        comida.Eventos.OfType<ComidaRegistradaEvent>().Should().HaveCount(2);

        comida.QuitarItem(item.Id).Should().BeTrue();
        comida.KcalTotal.Should().Be(234);
        comida.Eventos.OfType<ComidaModificadaEvent>().Should().ContainSingle();
    }

    [Fact]
    public void Una_sesion_sin_series_no_se_puede_finalizar_y_al_finalizar_publica_el_evento()
    {
        var plan = PlanEntrenamiento.Generar(new DateOnly(2026, 12, 14), PlantillaPlanPrincipiante.Rutinas, _ => null, Ahora);
        var rutina = plan.Rutina("A")!;
        var sesion = SesionEntrenamiento.Iniciar(new DateOnly(2026, 12, 14), rutina, 1, Ahora);

        sesion.Finalizar(null, Ahora).Error.Codigo.Should().Be(CodigosError.SesionSinSeries);

        sesion.RegistrarSerie(rutina.Ejercicios[1], 40, 12, null, Ahora).EsExitoso.Should().BeTrue();
        sesion.RegistrarSerie(rutina.Ejercicios[1], 40, 12, null, Ahora).Value.NumeroSerie.Should().Be(2);
        sesion.Finalizar("bien", Ahora.AddMinutes(50)).EsExitoso.Should().BeTrue();

        sesion.DuracionMin.Should().Be(50);
        sesion.Eventos.Should().ContainSingle().Which.Should().BeOfType<EntrenamientoCompletadoEvent>();
        sesion.RegistrarSerie(rutina.Ejercicios[1], 40, 12, null, Ahora).Error.Codigo.Should().Be(CodigosError.SesionNoEnCurso);
    }

    [Fact]
    public void Una_serie_de_otra_rutina_se_rechaza()
    {
        var plan = PlanEntrenamiento.Generar(new DateOnly(2026, 12, 14), PlantillaPlanPrincipiante.Rutinas, _ => null, Ahora);
        var sesion = SesionEntrenamiento.Iniciar(new DateOnly(2026, 12, 14), plan.Rutina("A")!, 1, Ahora);

        sesion.RegistrarSerie(plan.Rutina("B")!.Ejercicios[1], 20, 10, null, Ahora).Error.Codigo
            .Should().Be(CodigosError.EjercicioFueraDeRutina);
    }

    [Fact]
    public void Un_recordatorio_cumplido_no_se_notifica()
    {
        var recordatorio = Recordatorio.Crear(new DateOnly(2026, 12, 14), TipoRecordatorio.Peso, new TimeOnly(10, 0));
        recordatorio.MarcarCumplido(Ahora);

        recordatorio.MarcarNotificado(Guid.NewGuid(), Ahora).Should().BeFalse();
        recordatorio.Estado.Should().Be(EstadoRecordatorio.Cumplido);
    }

    [Fact]
    public void La_mejor_racha_se_conserva()
    {
        var racha = Racha.Crear(TipoRacha.Gym);
        racha.Actualizar(5, null, Ahora);
        racha.Actualizar(1, null, Ahora);

        racha.Should().BeEquivalentTo(new { Actual = 1, Mejor = 5 });
    }

    [Fact]
    public void Dias_de_semana_en_espanol_ida_y_vuelta()
    {
        foreach (var dia in Enum.GetValues<DiaSemana>())
        {
            dia.ADayOfWeek().ADiaSemana().Should().Be(dia);
        }

        DiaSemana.Domingo.ADayOfWeek().Should().Be(DayOfWeek.Sunday);
    }
}
