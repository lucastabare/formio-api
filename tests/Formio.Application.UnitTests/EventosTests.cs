using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Comidas;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Mediciones;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class PesoRegistradoTests
{
    [Fact]
    public async Task Marca_el_recordatorio_recalcula_el_progreso_y_genera_logros_con_notificacion()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());

        (await e.Enviar(new RegistrarPesoComando(Entorno.Lunes.AddHours(-1), 110m, null))).Valor();
        (await e.Enviar(new RegistrarPesoComando(null, 108.4m, "en ayunas"))).Valor();

        var recordatorio = await e.Leer(db => db.Recordatorios.SingleAsync(r => r.Tipo == TipoRecordatorio.Peso));
        recordatorio.Estado.Should().Be(EstadoRecordatorio.Cumplido);

        var perfil = await e.Perfil();
        perfil.Should().BeEquivalentTo(new { PesoActualKg = 108.4m, PesoInicialKg = 110m, PesoMinimoKg = 108.4m, KgBajados = 1.6m, KgParaObjetivo = 23.4m });
        perfil.TmbKcal.Should().NotBeNull();

        var logros = await e.Leer(db => db.Logros.Select(l => new { l.Tipo, l.Valor }).ToListAsync());
        logros.Should().BeEquivalentTo([new { Tipo = TipoLogro.KgBajado, Valor = 1m }, new { Tipo = TipoLogro.NuevoMinimo, Valor = 108.4m }]);

        var notificaciones = await e.Leer(db => db.Notificaciones.ToListAsync());
        notificaciones.Should().HaveCount(2).And.OnlyContain(n => n.Tipo == TipoNotificacion.Logro);

        (await e.Leer(db => db.ResumenesDiarios.CountAsync())).Should().Be(0, "el resumen del día nace con la primera comida");
    }

    [Fact]
    public async Task El_peso_cargado_antes_del_horario_evita_la_notificacion()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 105m, null));

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Peso))).Valor().Should().BeFalse();
        (await e.Leer(db => db.Notificaciones.CountAsync())).Should().Be(0);
    }

    [Fact]
    public async Task Sin_peso_a_la_hora_limite_crea_una_sola_notificacion()
    {
        await using var e = await new Entorno().ConPropietario();

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Peso))).Valor().Should().BeTrue();
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Peso))).Valor().Should().BeFalse();

        var notificacion = await e.Leer(db => db.Notificaciones.SingleAsync());
        notificacion.Titulo.Should().Be("No cargaste el peso de hoy");
        var recordatorio = await e.Leer(db => db.Recordatorios.SingleAsync());
        recordatorio.Should().BeEquivalentTo(new { Estado = EstadoRecordatorio.Notificado, NotificacionId = (Guid?)notificacion.Id });
    }

    [Fact]
    public async Task Un_peso_fuera_de_rango_falla_en_el_pipeline_de_validacion()
    {
        await using var e = await new Entorno().ConPropietario();

        var resultado = await e.Enviar(new RegistrarPesoComando(null, 12m, null));

        resultado.EsFallido.Should().BeTrue();
        resultado.Error.Tipo.Should().Be(TipoError.Validacion);
        resultado.Error.Detalles.Should().ContainSingle(d => d.Campo == "pesoKg");
        (await e.Leer(db => db.Pesajes.CountAsync())).Should().Be(0);
    }
}

public sealed class ComidaRegistradaTests
{
    private static ItemInput Item(string descripcion, decimal gramos, decimal kcal, decimal p, decimal c, decimal g) =>
        new(null, descripcion, gramos, kcal, p, c, g);

    [Fact]
    public async Task Recalcula_el_resumen_del_dia_al_crear_y_al_quitar_items()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 105m, null));

        var almuerzo = (await e.Enviar(new CrearComidaComando(null, TipoComida.Almuerzo, new TimeOnly(13, 0), null,
            [Item("Arroz", 180, 234, 4.9m, 50.4m, 0.5m), Item("Pechuga", 150, 247.5m, 46.5m, 0, 5.4m)]))).Valor();
        (await e.Enviar(new CrearComidaComando(null, TipoComida.Desayuno, null, null, [Item("Huevo", 100, 155, 13, 1.1m, 11)]))).Valor();

        var resumen = await e.Leer(db => db.ResumenesDiarios.SingleAsync(r => r.Fecha == e.Reloj.Hoy));
        resumen.Should().BeEquivalentTo(new { KcalConsumidas = 637m, ProteinaG = 64.4m, CantidadComidas = 2 });
        resumen.KcalObjetivo.Should().NotBeNull();

        (await e.Enviar(new QuitarItemComando(almuerzo.Id, almuerzo.Items[0].Id))).Valor();

        resumen = await e.Leer(db => db.ResumenesDiarios.SingleAsync(r => r.Fecha == e.Reloj.Hoy));
        resumen.KcalConsumidas.Should().Be(403m, "las kcal se redondean a entero por ítem");
    }

    [Fact]
    public async Task Item_de_catalogo_calcula_kcal_por_gramos()
    {
        await using var e = await new Entorno().ConPropietario();
        var arroz = Alimento.Crear(new DatosAlimento("Arroz blanco cocido", "Cereales", 130, 2.7m, 28, 0.3m, 0.4m, null, null), false);
        await e.Guardar(db => db.Alimentos.Add(arroz));

        var comida = (await e.Enviar(new CrearComidaComando(null, TipoComida.Cena, null, null,
            [new ItemInput(arroz.Id, "Arroz", 200, null, null, null, null)]))).Valor();

        comida.KcalTotal.Should().Be(260);
        comida.Items.Single().Origen.Should().Be(OrigenItem.Catalogo);
    }

    [Fact]
    public async Task Con_menos_de_dos_comidas_a_las_21_avisa()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new CrearComidaComando(null, TipoComida.Desayuno, null, null, [Item("Mate cocido", 250, 5, 0, 1, 0)]));

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Comidas))).Valor().Should().BeTrue();

        (await e.Leer(db => db.Notificaciones.SingleAsync())).Mensaje.Should().StartWith("Hoy cargaste una sola comida.");
    }
}

public sealed class EntrenamientoCompletadoTests
{
    [Fact]
    public async Task Finalizar_la_sesion_cumple_el_recordatorio_de_gym_y_actualiza_la_racha()
    {
        await using var e = await new Entorno().ConPropietario();
        (await e.Enviar(new GenerarPlanComando(null))).Valor();
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());

        var sesion = (await e.Enviar(new IniciarEntrenamientoComando(null, null))).Valor();
        sesion.CodigoRutina.Should().Be("A");
        var ejercicio = sesion.Rutina.Ejercicios.First(x => x.Tipo == TipoEjercicioPlan.Fuerza);

        (await e.Enviar(new RegistrarSerieComando(sesion.Id, ejercicio.RutinaEjercicioId, 20, 15, null))).Valor();
        e.Reloj.Ahora = Entorno.Lunes.AddMinutes(45);
        var final = (await e.Enviar(new FinalizarEntrenamientoComando(sesion.Id, null))).Valor();

        final.Estado.Should().Be(EstadoSesion.Completada);
        final.DuracionMin.Should().Be(45);
        (await e.Leer(db => db.Recordatorios.SingleAsync(r => r.Tipo == TipoRecordatorio.Gym))).Estado.Should().Be(EstadoRecordatorio.Cumplido);
        (await e.Leer(db => db.Rachas.SingleAsync(r => r.Tipo == TipoRacha.Gym))).Should().BeEquivalentTo(new { Tipo = TipoRacha.Gym, Actual = 1, Mejor = 1 });
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Gym))).Valor().Should().BeFalse();
    }

    [Fact]
    public async Task Sin_entrenar_un_dia_de_gym_avisa_que_tocaba()
    {
        await using var e = await new Entorno().ConPropietario();
        (await e.Enviar(new GenerarPlanComando(null))).Valor();

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Gym))).Valor().Should().BeTrue();

        (await e.Leer(db => db.Notificaciones.SingleAsync())).Titulo.Should().Be("Hoy tocaba gym");
    }

    [Fact]
    public async Task Un_dia_de_descanso_no_crea_recordatorio_de_gym()
    {
        await using var e = await new Entorno().ConPropietario();
        (await e.Enviar(new GenerarPlanComando(null))).Valor();
        e.Reloj.Ahora = Entorno.Lunes.AddDays(1);

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Gym))).Valor().Should().BeFalse();
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());

        (await e.Leer(db => db.Recordatorios.Select(r => r.Tipo).ToListAsync()))
            .Should().BeEquivalentTo([TipoRecordatorio.Peso, TipoRecordatorio.Comidas, TipoRecordatorio.Cinta, TipoRecordatorio.CintaSeguimiento],
                "es un día hábil: hay daily con cinta, pero no gym");
    }
}

public sealed class PerfilYMedicionTests
{
    [Fact]
    public async Task Actualizar_el_perfil_recalcula_metricas_y_reprograma_los_jobs()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 105m, null));
        await e.Enviar(new CrearComidaComando(null, TipoComida.Desayuno, null, null, [new ItemInput(null, "Yogur", 200, 120, 8, 14, 3)]));
        e.Programador.ClearReceivedCalls();

        await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Martes, DiaSemana.Jueves], new TimeOnly(20, 0), null, new TimeOnly(9, 30)));

        var perfil = await e.Perfil();
        perfil.Should().BeEquivalentTo(new { Imc = 33.1m, TmbKcal = 1978, TdeeKcal = 2719, KcalObjetivo = 2170, ProteinaObjetivoG = 136 });
        perfil.DiasGym.Should().Equal(DayOfWeek.Tuesday, DayOfWeek.Thursday);
        e.Programador.Received(1).ProgramarRecordatorios(Arg.Is<Perfil>(p => p.HoraLimitePeso == new TimeOnly(9, 30)));
        (await e.Leer(db => db.ResumenesDiarios.SingleAsync())).KcalObjetivo.Should().Be(2170);
    }

    [Fact]
    public async Task El_dia_de_cardio_no_puede_coincidir_con_un_dia_de_gym()
    {
        await using var e = await new Entorno().ConPropietario();

        var resultado = await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Lunes], new TimeOnly(19, 0), DiaSemana.Lunes, new TimeOnly(10, 0)));

        resultado.Error.Tipo.Should().Be(TipoError.Validacion);
    }

    [Fact]
    public async Task Registrar_una_medicion_calcula_el_porcentaje_de_grasa_US_Navy()
    {
        await using var e = await new Entorno().ConPropietario();

        await e.Enviar(new RegistrarMedicionComando(null, 110, 42, null, 112, 36, 64, null));

        var medicion = await e.Leer(db => db.Mediciones.SingleAsync());
        medicion.PorcentajeGrasa.Should().BeApproximately(30.3m, 0.2m);
        (await e.Perfil()).PorcentajeGrasa.Should().Be(medicion.PorcentajeGrasa);
    }
}
