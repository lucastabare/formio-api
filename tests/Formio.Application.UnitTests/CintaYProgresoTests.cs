using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Cinta;
using Formio.Application.Funcionalidades.Comidas;
using Formio.Application.Funcionalidades.Dashboard;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class CintaTests
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(Entorno.Lunes);

    [Fact]
    public async Task Sin_ningun_pesaje_no_se_puede_registrar_la_cinta()
    {
        await using var e = await new Entorno().ConPropietario();

        var resultado = await e.Enviar(new RegistrarSesionCintaComando(null, 15, 3.0m, 0m, null));

        resultado.Error.Should().BeEquivalentTo(new { Tipo = TipoError.Conflicto, Codigo = CodigosError.SinPeso });
    }

    [Fact]
    public async Task No_se_puede_correr_en_la_cinta()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 100m, null));

        (await e.Enviar(new RegistrarSesionCintaComando(null, 15, 6.0m, 0m, null))).Error.Tipo.Should().Be(TipoError.Validacion);
        (await e.Enviar(new RegistrarSesionCintaComando(Entorno.Lunes.AddHours(2), 15, 3.0m, 0m, null))).Error.Tipo
            .Should().Be(TipoError.Validacion, "la fecha no puede ser futura");
    }

    [Fact]
    public async Task Registrar_la_cinta_suma_kcal_al_dia_actualiza_la_racha_y_cumple_los_recordatorios()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 100m, null));
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());

        var sesion = (await e.Enviar(new RegistrarSesionCintaComando(null, 15, 3.0m, 0m, null))).Valor();

        sesion.Should().BeEquivalentTo(new { Fecha = Hoy, FechaHoraInicio = Entorno.Lunes.AddMinutes(-15), PesoKgUsado = 100m, KcalEstimadas = 63.8m });
        (await e.Leer(db => db.ResumenesDiarios.SingleAsync(r => r.Fecha == Hoy)))
            .Should().BeEquivalentTo(new { KcalQuemadasCinta = 63.8m, KcalQuemadasGym = 0m, CantidadComidas = 0 });
        (await e.Leer(db => db.Rachas.SingleAsync(r => r.Tipo == TipoRacha.Actividad))).Actual.Should().Be(1);
        (await e.Leer(db => db.Recordatorios
                .Where(r => r.Tipo == TipoRecordatorio.Cinta || r.Tipo == TipoRecordatorio.CintaSeguimiento)
                .Select(r => r.Estado).ToListAsync()))
            .Should().Equal(EstadoRecordatorio.Cumplido, EstadoRecordatorio.Cumplido);
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Cinta))).Valor().Should().BeFalse();
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.CintaSeguimiento))).Valor().Should().BeFalse();
    }

    [Fact]
    public async Task Aviso_de_la_daily_con_el_objetivo_y_seguimiento_suave_si_no_camino()
    {
        await using var e = await new Entorno().ConPropietario();

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Cinta))).Valor().Should().BeTrue();
        e.Reloj.Ahora = Entorno.Lunes.AddHours(2.5);
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.CintaSeguimiento))).Valor().Should().BeTrue();

        var notificaciones = await e.Leer(db => db.Notificaciones.OrderBy(n => n.FechaHora).Select(n => new { n.Titulo, n.Mensaje }).ToListAsync());
        notificaciones.Should().BeEquivalentTo(new[]
        {
            new { Titulo = "En 5 min arranca la daily: subite a la cinta", Mensaje = "Objetivo de hoy: 15 min a 3,0 km/h con 0 % de inclinación." },
            new { Titulo = "¿Caminaste en la daily?", Mensaje = "Todavía no registraste la cinta de hoy. Si caminaste, cargala; si no, no pasa nada: mañana seguimos." }
        }, o => o.WithStrictOrdering());
        (await e.Leer(db => db.Recordatorios.SingleAsync(r => r.Tipo == TipoRecordatorio.Cinta))).FechaHoraProgramada
            .Should().Be(Hoy.ToDateTime(new TimeOnly(9, 25)));
    }

    [Fact]
    public async Task Sin_cinta_no_hay_recordatorios_ni_jobs_de_la_daily()
    {
        await using var e = await new Entorno().ConPropietario();
        var perfil = await e.Perfil();
        ProgramadorJobsHangfire.CronCinta(perfil, TipoRecordatorio.Cinta).Should().Be("25 9 * * 1,2,3,4,5");
        ProgramadorJobsHangfire.CronCinta(perfil, TipoRecordatorio.CintaSeguimiento).Should().Be("30 11 * * 1,2,3,4,5");

        await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Lunes], new TimeOnly(19, 0), null, new TimeOnly(10, 0), TieneCinta: false));
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());

        perfil = await e.Perfil();
        ProgramadorJobsHangfire.CronCinta(perfil, TipoRecordatorio.Cinta).Should().BeNull();
        e.Programador.Received().ProgramarRecordatorios(Arg.Is<Perfil>(p => !p.TieneCinta));
        (await e.Leer(db => db.Recordatorios.AnyAsync(r => r.Tipo == TipoRecordatorio.Cinta))).Should().BeFalse();
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Cinta))).Valor().Should().BeFalse();
    }

    [Fact]
    public async Task La_daily_se_edita_en_el_perfil_y_se_conserva_si_no_viene()
    {
        await using var e = await new Entorno().ConPropietario();
        LecturaDePerfil.Configurar(e);

        var dto = (await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Lunes], new TimeOnly(19, 0), null, new TimeOnly(10, 0), new TimeOnly(10, 0), [DiaSemana.Martes, DiaSemana.Jueves], true))).EsExitoso;
        dto.Should().BeTrue();
        await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Lunes], new TimeOnly(19, 0), null, new TimeOnly(10, 0)));

        var perfil = await e.Perfil();
        perfil.Should().BeEquivalentTo(new { HoraDaily = new TimeOnly(10, 0), TieneCinta = true });
        perfil.DiasDaily.Should().Equal(DayOfWeek.Tuesday, DayOfWeek.Thursday);
        (await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Lunes], new TimeOnly(19, 0), null, new TimeOnly(10, 0), null, [DiaSemana.Martes, DiaSemana.Martes]))).Error.Tipo
            .Should().Be(TipoError.Validacion);
    }

    [Fact]
    public async Task Hoy_e_historial_siguen_el_plan_progresivo()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 100m, null));
        var lunesPasado = Entorno.Lunes.AddDays(-7).AddMinutes(30);
        for (var i = 0; i < 3; i++)
        {
            (await e.Enviar(new RegistrarSesionCintaComando(lunesPasado.AddDays(i), 15, 3.0m, 0m, null))).Valor();
        }

        (await e.Enviar(new RegistrarSesionCintaComando(null, 20, 3.2m, 1m, "con la daily larga"))).Valor();

        var hoy = (await e.Enviar(new ObtenerCintaHoyConsulta())).Valor();
        hoy.Should().BeEquivalentTo(new
        {
            Fecha = Hoy,
            TieneCinta = true,
            EsDiaDaily = true,
            HoraDaily = new TimeOnly(9, 30),
            Objetivo = new { Nivel = 2, Minutos = 20, VelocidadMinKmh = 3.2m, InclinacionMinPct = 1m, KcalEstimadas = CalculadoraGasto.KcalCaminata(20, 3.2m, 1m, 100m) },
            Semana = new { Numero = 2, Inicio = Hoy, DiasCompletos = 1, DiasParaAvanzar = 3 },
            Hecho = new { Minutos = 20, Kcal = CalculadoraGasto.KcalCaminata(20, 3.2m, 1m, 100m), Cumplido = true }
        });

        var historial = (await e.Enviar(new ObtenerHistorialCintaConsulta(Hoy.AddDays(-7), Hoy))).Valor();
        historial.Sesiones.Should().HaveCount(4);
        historial.Semanas.Should().BeEquivalentTo(new[]
        {
            new { Inicio = Hoy.AddDays(-7), Numero = 1, Nivel = 1, DiasCompletos = 3, Completa = true, Minutos = 45, Kcal = 3 * 63.8m },
            new { Inicio = Hoy, Numero = 2, Nivel = 2, DiasCompletos = 1, Completa = false, Minutos = 20, Kcal = hoy.Hecho.Kcal }
        }, o => o.WithStrictOrdering());
        historial.TotalMinutos.Should().Be(65);
        (await e.Enviar(new ObtenerHistorialCintaConsulta(Hoy, Hoy.AddDays(-1)))).Error.Tipo.Should().Be(TipoError.Validacion);
    }

    [Fact]
    public async Task Finalizar_el_gym_suma_kcal_por_MET_y_cuenta_para_la_racha_de_actividad()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 100m, null));
        (await e.Enviar(new GenerarPlanComando(null))).Valor();
        var sesion = (await e.Enviar(new IniciarEntrenamientoComando(null, null))).Valor();
        var ejercicio = sesion.Rutina.Ejercicios.First(x => x.Tipo == TipoEjercicioPlan.Fuerza);
        (await e.Enviar(new RegistrarSerieComando(sesion.Id, ejercicio.RutinaEjercicioId, 20, 15, null))).Valor();
        e.Reloj.Ahora = Entorno.Lunes.AddMinutes(45);

        (await e.Enviar(new FinalizarEntrenamientoComando(sesion.Id, null))).Valor();

        (await e.Leer(db => db.ResumenesDiarios.SingleAsync())).KcalQuemadasGym.Should().Be(262.5m, "3,5 MET × 100 kg × 0,75 h");
        (await e.Leer(db => db.Rachas.SingleAsync(r => r.Tipo == TipoRacha.Actividad))).Actual.Should().Be(1);
    }
}

public sealed class PesoInicialTests
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(Entorno.Lunes);

    /// <summary>Los comandos de perfil responden releyendo con Dapper (stub en los tests); el estado se verifica en la base.</summary>
    private static async Task<Entorno> NuevoEntorno()
    {
        var e = await new Entorno().ConPropietario();
        LecturaDePerfil.Configurar(e);
        return e;
    }

    [Fact]
    public async Task El_peso_inicial_manual_recalcula_el_progreso_y_se_puede_volver_al_primer_pesaje()
    {
        await using var e = await NuevoEntorno();
        await e.Enviar(new RegistrarPesoComando(Entorno.Lunes.AddDays(-7), 108m, null));
        await e.Enviar(new RegistrarPesoComando(null, 105m, null));
        (await e.Perfil()).Should().BeEquivalentTo(new { PesoInicialKg = 108m, FechaPesoInicial = (DateOnly?)Hoy.AddDays(-7), KgBajados = 3m });

        (await e.Enviar(new DefinirPesoInicialComando(112m, new DateOnly(2026, 11, 1)))).Valor();

        (await e.Perfil()).Should().BeEquivalentTo(new
        {
            PesoInicialManualKg = 112m,
            PesoInicialKg = 112m,
            FechaPesoInicial = (DateOnly?)new DateOnly(2026, 11, 1),
            KgBajados = 7m,
            ProgresoObjetivoPct = 25.9m
        });

        (await e.Enviar(new DefinirPesoInicialComando(null, null))).Valor();
        (await e.Perfil()).Should().BeEquivalentTo(new
        {
            PesoInicialManualKg = (decimal?)null,
            PesoInicialKg = 108m,
            FechaPesoInicial = (DateOnly?)Hoy.AddDays(-7),
            KgBajados = 3m
        });
    }

    [Fact]
    public async Task Sin_fecha_el_peso_inicial_es_de_hoy_y_no_acepta_fechas_futuras()
    {
        await using var e = await NuevoEntorno();

        (await e.Enviar(new DefinirPesoInicialComando(110m, null))).Valor();
        (await e.Perfil()).FechaPesoInicialManual.Should().Be(Hoy);
        (await e.Enviar(new DefinirPesoInicialComando(110m, Hoy.AddDays(1)))).Error.Tipo.Should().Be(TipoError.Validacion);
        (await e.Enviar(new DefinirPesoInicialComando(20m, null))).Error.Tipo.Should().Be(TipoError.Validacion);
    }

    [Fact]
    public async Task Los_logros_de_kilos_cuentan_desde_el_peso_inicial_manual()
    {
        await using var e = await NuevoEntorno();
        (await e.Enviar(new DefinirPesoInicialComando(110m, Hoy.AddDays(-30)))).Valor();

        await e.Enviar(new RegistrarPesoComando(null, 108.5m, null));

        (await e.Leer(db => db.Logros.Select(l => new { l.Tipo, l.Valor }).ToListAsync()))
            .Should().BeEquivalentTo([new { Tipo = TipoLogro.KgBajado, Valor = 1m }], "el primer pesaje ya está 1,5 kg abajo del inicial");
    }

    [Theory]
    [InlineData(110.0, 108.0, OrigenPesoInicial.Manual)]
    [InlineData(null, 108.0, OrigenPesoInicial.PrimerPesaje)]
    [InlineData(null, null, null)]
    public void El_perfil_informa_de_donde_sale_el_peso_inicial(double? manual, double? efectivo, OrigenPesoInicial? origen)
    {
        var fila = new PerfilFila
        {
            PesoInicialManualKg = (decimal?)manual,
            PesoInicialKg = (decimal?)efectivo,
            FechaPesoInicialManual = new DateOnly(2026, 11, 1),
            FechaPesoInicial = new DateOnly(2026, 11, 1),
            DiasGymTexto = "1",
            DiasDailyTexto = "1,2"
        };

        var dto = fila.ADto();

        dto.Calculados.OrigenPesoInicial.Should().Be(origen);
        dto.FechaPesoInicial.Should().Be(manual is null ? null : new DateOnly(2026, 11, 1));
        dto.Calculados.FechaPesoInicial.Should().Be(efectivo is null ? null : new DateOnly(2026, 11, 1));
        dto.DiasDaily.Should().Equal(DiaSemana.Lunes, DiaSemana.Martes);
    }
}

public sealed class LecturasProgresoTests
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(Entorno.Lunes);

    private static void ConPerfil(Entorno e, PerfilFila? fila) =>
        e.Lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(fila);

    private static void ConPesajes(Entorno e, IReadOnlyList<PesajeFila> pesajes) =>
        e.Lectura.ListarAsync<PesajeFila>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(pesajes);

    [Fact]
    public async Task Progreso_con_serie_diaria_ritmo_y_fecha_estimada()
    {
        await using var e = new Entorno();
        ConPerfil(e, new PerfilFila
        {
            PesoInicialKg = 112m, PesoInicialManualKg = 112m, FechaPesoInicial = Hoy.AddDays(-27), FechaPesoInicialManual = Hoy.AddDays(-27),
            PesoActualKg = 107.3m, PesoObjetivoKg = 85m, KgBajados = 4.7m, KgParaObjetivo = 22.3m, ProgresoObjetivoPct = 17.4m
        });
        ConPesajes(e, Enumerable.Range(0, 28).Where(i => i != 5)
            .Select(i => new PesajeFila { FechaHora = Hoy.AddDays(-27 + i).ToDateTime(new TimeOnly(8, 0)), PesoKg = 110m - 0.1m * i })
            .ToList());

        var progreso = (await e.Enviar(new ObtenerProgresoPesoConsulta(null, null))).Valor();

        progreso.Should().BeEquivalentTo(new
        {
            Desde = Hoy.AddDays(-27),
            Hasta = Hoy,
            PesoInicialKg = 112m,
            OrigenPesoInicial = OrigenPesoInicial.Manual,
            PesoActualKg = 107.3m,
            KgBajados = 4.7m,
            ProgresoObjetivoPct = 17.4m,
            RitmoSemanalKg = -0.7m,
            FechaEstimadaObjetivo = AnalizadorPesos.FechaEstimadaObjetivo(Hoy, 22.3m, -0.7m)
        });
        progreso.Serie.Should().HaveCount(28);
        progreso.Serie[5].Should().BeEquivalentTo(new { Fecha = Hoy.AddDays(-22), PesoKg = (decimal?)null });
        progreso.Serie[5].MediaMovil7.Should().NotBeNull("la ventana de 7 días tiene pesajes");
        progreso.Serie[^1].PesoKg.Should().Be(107.3m);
    }

    [Fact]
    public async Task Progreso_sin_perfil_ni_pesajes()
    {
        await using var e = new Entorno();
        ConPerfil(e, null);
        ConPesajes(e, []);

        var progreso = (await e.Enviar(new ObtenerProgresoPesoConsulta(null, null))).Valor();

        progreso.Desde.Should().Be(Hoy.AddDays(-89));
        progreso.Serie.Should().HaveCount(90).And.OnlyContain(p => p.PesoKg == null && p.MediaMovil7 == null);
        progreso.Should().BeEquivalentTo(new { RitmoSemanalKg = (decimal?)null, FechaEstimadaObjetivo = (DateOnly?)null, OrigenPesoInicial = (OrigenPesoInicial?)null });
        (await e.Enviar(new ObtenerProgresoPesoConsulta(Hoy, Hoy.AddDays(-1)))).Error.Tipo.Should().Be(TipoError.Validacion);
    }

    [Fact]
    public void Historial_de_calorias_con_balance_y_promedio_de_los_dias_con_registro()
    {
        var filas = new[]
        {
            new ResumenHistorialFila
            {
                Fecha = Hoy.AddDays(-2), CantidadComidas = 3, KcalConsumidas = 2000m, KcalObjetivo = 2100, ProteinaG = 120m,
                ProteinaObjetivoG = 136, KcalQuemadasCinta = 60m, KcalQuemadasGym = 250m
            },
            new ResumenHistorialFila { Fecha = Hoy, CantidadComidas = 0, KcalObjetivo = 2100, KcalQuemadasCinta = 70m }
        };

        var historial = HistorialCaloriasHandler.Armar(Hoy.AddDays(-2), Hoy, filas, 2170, 140);

        historial.Dias.Should().BeEquivalentTo(new object[]
        {
            new { CantidadComidas = 3, KcalObjetivo = 2100, KcalQuemadas = new { Cinta = 60m, Gym = 250m, Total = 310m }, KcalNetas = 1690m, BalanceKcal = -410m, ProteinaObjetivoG = 136 },
            new { CantidadComidas = 0, KcalObjetivo = 2170, KcalNetas = (decimal?)null, BalanceKcal = (decimal?)null, ProteinaObjetivoG = 140 },
            new { CantidadComidas = 0, KcalQuemadas = new { Total = 70m }, KcalNetas = (decimal?)null }
        }, o => o.WithStrictOrdering());
        historial.Promedio.Should().BeEquivalentTo(new
        {
            KcalConsumidas = 2000m, KcalObjetivo = 2100m, KcalQuemadas = 310m, KcalNetas = 1690m, BalanceKcal = -410m,
            ProteinaG = 120m, ProteinaObjetivoG = 136m
        });
        historial.Should().BeEquivalentTo(new { DiasConRegistro = 1, DiasTotales = 3 });
        HistorialCaloriasHandler.Armar(Hoy, Hoy, [], null, null).Promedio.Should().BeNull();
    }

    [Fact]
    public async Task Historial_de_calorias_por_defecto_30_dias_y_hasta_366()
    {
        await using var e = new Entorno();
        ConPerfil(e, null);
        e.Lectura.ListarAsync<ResumenHistorialFila>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(new List<ResumenHistorialFila>());

        (await e.Enviar(new HistorialCaloriasConsulta(null, null))).Valor().Dias.Should().HaveCount(30);
        (await e.Enviar(new HistorialCaloriasConsulta(Hoy.AddDays(-365), Hoy))).Valor().Dias.Should().HaveCount(366);
        (await e.Enviar(new HistorialCaloriasConsulta(Hoy.AddDays(-366), Hoy))).Error.Tipo.Should().Be(TipoError.Validacion);
    }

    [Fact]
    public async Task Dashboard_con_progreso_kcal_quemadas_cinta_y_racha_de_actividad()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(null, 100m, null));
        ConPerfil(e, new PerfilFila { PesoInicialKg = 110m, PesoActualKg = 100m, KgBajados = 10m, KgParaObjetivo = 15m, ProgresoObjetivoPct = 40m, KcalObjetivo = 2100 });
        ConPesajes(e, []);
        e.Lectura.ListarAsync<KcalDiaFila>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(new List<KcalDiaFila>
        {
            new() { Fecha = Hoy, KcalConsumidas = 1500m, CantidadComidas = 2, KcalQuemadasCinta = 63.8m },
            new() { Fecha = Hoy.AddDays(-1), KcalQuemadasCinta = 50m }
        });
        e.Lectura.PrimeroAsync<RachaDto>(ObtenerRachaHandler.Sql, Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(new RachaDto { Actual = 3, Mejor = 4 });
        e.Lectura.PrimeroAsync<RachaDto>(ObtenerDashboardHandler.SqlRachaActividad, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(new RachaDto { Actual = 5, Mejor = 6 });
        e.Lectura.EscalarAsync<int>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(2);

        var dashboard = (await e.Enviar(new ObtenerDashboardConsulta())).Valor();

        dashboard.Hoy.Should().BeEquivalentTo(new
        {
            KcalConsumidas = 1500m,
            KcalQuemadas = new { Cinta = 63.8m, Gym = 0m, Total = 63.8m },
            KcalNetas = 1436.2m,
            Cinta = new { TieneCinta = true, EsDiaDaily = true, Objetivo = new { Nivel = 1, Minutos = 15, KcalEstimadas = 63.8m }, MinutosHechos = 0, Cumplido = false },
            Racha = new { Actual = 3 },
            RachaActividad = new { Actual = 5, Mejor = 6 },
            NotificacionesNoLeidas = 2
        });
        dashboard.Progreso.Should().BeEquivalentTo(new { PesoInicialKg = 110m, PesoActualKg = 100m, KgBajados = 10m, ProgresoObjetivoPct = 40m });
        dashboard.Tendencia30Dias[^2].Kcal.Should().BeNull("ese día solo hubo actividad, no comidas");
        dashboard.Tendencia30Dias[^1].Kcal.Should().Be(1500m);
    }
}

internal static class LecturaDePerfil
{
    public static void Configurar(Entorno e) =>
        e.Lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(new PerfilFila { DiasGymTexto = "1,3,5", DiasDailyTexto = "1,2,3,4,5" });
}
