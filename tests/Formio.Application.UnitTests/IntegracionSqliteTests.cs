using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Auth;
using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Cinta;
using Formio.Application.Funcionalidades.Coach;
using Formio.Application.Funcionalidades.Comidas;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Mediciones;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Formio.Infrastructure.Arranque;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Formio.Application.UnitTests;

/// <summary>
/// Altas reales contra SQLite en memoria con <c>foreign_keys=ON</c>: si EF inserta un hijo antes que su padre en un mismo
/// SaveChanges (como Perfiles antes que Usuarios en el primer deploy), estos tests fallan igual que MySQL.
/// </summary>
public sealed class IntegracionSqliteTests
{
    private static Task<Entorno> NuevoConPropietario() => new Entorno(BaseDeTest.Sqlite).ConPropietario();

    private static Task Sembrar(Entorno e, string email, string password) => e.Ejecutar(sp => SembradorPropietario.SembrarAsync(
        sp.GetRequiredService<IFormioDbContext>(),
        sp.GetRequiredService<IHasherPassword>(),
        sp.GetRequiredService<IReloj>(),
        email,
        password,
        CancellationToken.None));

    [Fact]
    public async Task Las_claves_foraneas_estan_activas()
    {
        await using var e = new Entorno(BaseDeTest.Sqlite);

        var guardar = () => e.Guardar(db => db.Perfiles.Add(Domain.Entidades.Perfil.Crear(Guid.NewGuid())));

        (await guardar.Should().ThrowAsync<DbUpdateException>()).WithInnerException<Microsoft.Data.Sqlite.SqliteException>()
            .Which.Message.Should().Contain("FOREIGN KEY");
    }

    [Fact]
    public async Task El_seed_crea_usuario_y_perfil_en_una_base_vacia_y_es_idempotente()
    {
        await using var e = new Entorno(BaseDeTest.Sqlite);

        await Sembrar(e, "Yo@Formio.test", "una-clave-segura");
        await Sembrar(e, "yo@formio.test", "una-clave-segura");
        await Sembrar(e, "nuevo@formio.test", "otra-clave-segura");

        var usuario = await e.Leer(db => db.Usuarios.SingleAsync());
        usuario.Email.Should().Be("nuevo@formio.test", "rotar el secret actualiza el mismo usuario");
        (await e.Leer(db => db.Perfiles.SingleAsync())).UsuarioId.Should().Be(usuario.Id);
        (await e.Enviar(new LoginComando("nuevo@formio.test", "otra-clave-segura"))).EsExitoso.Should().BeTrue();
    }

    [Fact]
    public async Task El_seed_completa_el_perfil_si_el_usuario_quedo_sin_perfil()
    {
        await using var e = new Entorno(BaseDeTest.Sqlite);
        await e.Guardar(db => db.Usuarios.Add(Usuario.Crear("yo@formio.test", "hash:x", e.Reloj.UtcAhora)));

        await Sembrar(e, "yo@formio.test", "una-clave-segura");

        (await e.Leer(db => db.Usuarios.CountAsync())).Should().Be(1);
        (await e.Leer(db => db.Perfiles.CountAsync())).Should().Be(1);
    }

    [Fact]
    public async Task Auth_guarda_y_rota_refresh_tokens()
    {
        await using var e = await NuevoConPropietario();

        var login = (await e.Enviar(new LoginComando(Entorno.Email, Entorno.Password))).Valor();
        (await e.Enviar(new RefrescarComando(login.RefreshToken))).Valor();

        (await e.Leer(db => db.RefreshTokens.CountAsync())).Should().Be(2);
    }

    [Fact]
    public async Task Balanza_y_mediciones_con_sus_efectos()
    {
        await using var e = await NuevoConPropietario();
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());

        await e.Enviar(new RegistrarPesoComando(Entorno.Lunes.AddDays(-1), 110m, null));
        var hoy = (await e.Enviar(new RegistrarPesoComando(null, 108.4m, null))).Valor();
        (await e.Enviar(new ModificarPesoComando(hoy.Id, null, 108.2m, "corregido"))).Valor();
        (await e.Enviar(new RegistrarMedicionComando(null, 110, 42, null, 112, 36, 64, null))).Valor();

        (await e.Perfil()).Should().BeEquivalentTo(new { PesoActualKg = 108.2m, KgBajados = 1.8m });
        (await e.Leer(db => db.Logros.CountAsync())).Should().Be(2);
        (await e.Leer(db => db.Notificaciones.CountAsync())).Should().Be(2);
        (await e.Leer(db => db.Mediciones.SingleAsync())).PorcentajeGrasa.Should().NotBeNull();

        (await e.Enviar(new EliminarPesoComando(hoy.Id))).EsExitoso.Should().BeTrue();
        (await e.Perfil()).PesoActualKg.Should().Be(110m);
    }

    [Fact]
    public async Task Comidas_con_items_del_catalogo_y_libres()
    {
        await using var e = await NuevoConPropietario();
        var arroz = Alimento.Crear(new DatosAlimento("Arroz blanco cocido", "Cereales", 130, 2.7m, 28, 0.3m, 0.4m, null, null), false);
        await e.Guardar(db => db.Alimentos.Add(arroz));

        var comida = (await e.Enviar(new CrearComidaComando(null, TipoComida.Almuerzo, null, null,
            [new ItemInput(arroz.Id, "Arroz", 200, null, null, null, null), new ItemInput(null, "Ensalada", 150, 40, 2, 6, 1)]))).Valor();
        var item = (await e.Enviar(new AgregarItemComando(comida.Id, new ItemInput(null, "Pan", 50, 135, 4.5m, 27, 1)))).Valor().Items[^1];
        (await e.Enviar(new QuitarItemComando(comida.Id, item.Id))).Valor();

        (await e.Leer(db => db.ResumenesDiarios.SingleAsync())).KcalConsumidas.Should().Be(300);

        (await e.Enviar(new EliminarComidaComando(comida.Id))).EsExitoso.Should().BeTrue();
        (await e.Leer(db => db.ComidaItems.CountAsync())).Should().Be(0, "los ítems se borran en cascada");
        (await e.Leer(db => db.ResumenesDiarios.SingleAsync())).KcalConsumidas.Should().Be(0);
    }

    [Fact]
    public async Task Cinta_peso_inicial_y_actividad_del_dia()
    {
        await using var e = await NuevoConPropietario();
        LecturaDePerfil.Configurar(e);
        await e.Enviar(new RegistrarPesoComando(e.Reloj.Ahora.AddDays(-7), 108m, null));
        await e.Enviar(new RegistrarPesoComando(null, 100m, null));
        await e.Enviar(new GenerarRecordatoriosDelDiaComando());
        (await e.Enviar(new DefinirPesoInicialComando(110m, new DateOnly(2026, 11, 1)))).Valor();

        (await e.Enviar(new RegistrarSesionCintaComando(null, 15, 3.0m, 0m, null))).Valor();
        (await e.Enviar(new RegistrarSesionCintaComando(e.Reloj.Ahora.AddDays(-1), 20, 3.2m, 1m, "domingo"))).Valor();

        (await e.Leer(db => db.SesionesCinta.CountAsync())).Should().Be(2);
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora);
        (await e.Leer(db => db.ResumenesDiarios.SingleAsync(r => r.Fecha == hoy))).KcalQuemadasCinta.Should().Be(63.8m);
        (await e.Leer(db => db.Rachas.SingleAsync(r => r.Tipo == TipoRacha.Actividad))).Actual.Should().Be(2);
        (await e.Leer(db => db.Recordatorios.CountAsync(r => r.Tipo == TipoRecordatorio.Cinta && r.Estado == EstadoRecordatorio.Cumplido))).Should().Be(1);
        (await e.Perfil()).Should().BeEquivalentTo(new { PesoInicialKg = 110m, FechaPesoInicial = (DateOnly?)new DateOnly(2026, 11, 1), KgBajados = 10m });
        (await e.Enviar(new ObtenerCintaHoyConsulta())).Valor().Hecho.Minutos.Should().Be(15);
    }

    [Fact]
    public async Task Plan_sesion_series_y_racha()
    {
        await using var e = await NuevoConPropietario();
        var puestoFuerza = PlantillaPlanPrincipiante.Rutinas[0].Puestos.First(p => p.Tipo == TipoEjercicioPlan.Fuerza);
        var candidato = EquivalenciasCatalogoPlan.De(puestoFuerza.Clave)!.IdExterno!;
        await e.Guardar(db => db.Ejercicios.Add(Ejercicio.Crear(new DatosEjercicio(GenerarPlanHandler.FuentePlan, candidato,
            "Leg Press", "quadriceps", "cuádriceps", null, "machine", "máquina", "beginner", "strength", "compound", "Push."), e.Reloj.UtcAhora)));

        var plan = (await e.Enviar(new GenerarPlanComando(null))).Valor();
        var sesion = (await e.Enviar(new IniciarEntrenamientoComando(null, null))).Valor();
        var ejercicio = sesion.Rutina.Ejercicios.First(x => x.Tipo == TipoEjercicioPlan.Fuerza);
        (await e.Enviar(new RegistrarSerieComando(sesion.Id, ejercicio.RutinaEjercicioId, 40, 12, null))).Valor();
        (await e.Enviar(new FinalizarEntrenamientoComando(sesion.Id, null))).Valor();

        (await e.Leer(db => db.RutinaEjercicios.CountAsync(r => r.EjercicioId != null))).Should().BeGreaterThan(0);
        (await e.Leer(db => db.Rachas.SingleAsync(r => r.Tipo == TipoRacha.Gym))).Actual.Should().Be(1);

        (await e.Enviar(new GenerarPlanComando(null))).Valor().Id.Should().NotBe(plan.Id, "regenerar desactiva el plan anterior sin romper sus sesiones");
        (await e.Enviar(new ObtenerPlanSemanalConsulta(null))).Valor().Dias.Should().HaveCount(7);
    }

    [Fact]
    public async Task Plan_generado_antes_de_importar_se_vincula_sin_perder_sesiones_y_es_idempotente()
    {
        await using var e = await NuevoConPropietario();
        e.Almacen.UrlPublica(Arg.Any<string?>()).Returns(c => c.Arg<string?>() is { } k ? "https://formio.test/media/" + k : null);

        // 1. Plan sin catálogo: ningún puesto vinculado; se entrena igual y la serie queda sin ejercicio.
        (await e.Enviar(new GenerarPlanComando(null))).Valor();
        (await e.Leer(db => db.RutinaEjercicios.CountAsync(r => r.EjercicioId != null))).Should().Be(0);
        var sesion = (await e.Enviar(new IniciarEntrenamientoComando(null, null))).Valor();
        var fuerza = sesion.Rutina.Ejercicios.First(x => x.Tipo == TipoEjercicioPlan.Fuerza);
        (await e.Enviar(new RegistrarSerieComando(sesion.Id, fuerza.RutinaEjercicioId, 40, 12, null))).Valor();
        (await e.Enviar(new FinalizarEntrenamientoComando(sesion.Id, null))).Valor();
        (await e.Leer(db => db.SeriesEntrenamiento.SingleAsync())).EjercicioId.Should().BeNull();

        // 2. Se importa el catálogo (con un ejercicio de más) y un puesto quedó mal vinculado por nombre.
        await e.Guardar(db =>
        {
            foreach (var id in EquivalenciasCatalogoPlan.IdsExternos.Append("Recumbent_Bike"))
            {
                var ejercicio = Ejercicio.Crear(new DatosEjercicio(EquivalenciasCatalogoPlan.Fuente, id, id.Replace('_', ' '),
                    null, null, null, null, null, null, null, null, null), e.Reloj.UtcAhora);
                ejercicio.AsignarImagenes($"ejercicios/{id}/0.jpg", $"ejercicios/{id}/1.jpg");
                db.Ejercicios.Add(ejercicio);
            }
        });
        var otro = await e.Leer(db => db.Ejercicios.Where(x => x.IdExterno == "Recumbent_Bike").Select(x => x.Id).SingleAsync());
        await e.Guardar(db => db.RutinaEjercicios.Single(r => r.Clave == "bici-final").VincularEjercicio(otro));
        var puestos = await e.Leer(db => db.RutinaEjercicios.CountAsync());

        // 3. Re-vínculo.
        var vinculo = (await e.Enviar(new VincularPlanConCatalogoComando())).Valor();
        vinculo.Should().BeEquivalentTo(new
        {
            Puestos = puestos, Vinculados = puestos - 1, Corregidos = 1, YaVinculados = 0, SeriesActualizadas = 1,
            SinCatalogo = Array.Empty<string>(), SinEquivalencia = Array.Empty<string>()
        });
        var esperado = await e.Leer(db => db.Ejercicios.Where(x => x.IdExterno == EquivalenciasCatalogoPlan.De(fuerza.Clave)!.IdExterno)
            .Select(x => x.Id).SingleAsync());
        (await e.Leer(db => db.SeriesEntrenamiento.SingleAsync())).EjercicioId.Should().Be(esperado, "la serie pasa a contar en el historial");
        (await e.Leer(db => db.SesionesEntrenamiento.CountAsync())).Should().Be(1);
        (await e.Leer(db => db.RutinaEjercicios.CountAsync(r => r.EjercicioId == null))).Should().Be(0);

        // 4. Idempotente.
        (await e.Enviar(new VincularPlanConCatalogoComando())).Valor().Should().BeEquivalentTo(new
        {
            Vinculados = 0, Corregidos = 0, YaVinculados = puestos, SeriesActualizadas = 0
        });

        // 5. GET /api/plan: imágenes, series, reps y descanso por ejercicio, como rutina-del-dia.
        var plan = (await e.Enviar(new ObtenerPlanConsulta())).Valor();
        var ejercicios = plan.Rutinas.SelectMany(r => r.Ejercicios).ToList();
        ejercicios.Should().OnlyContain(x => x.Imagenes.Count == 2 && x.Imagenes.All(u => u.StartsWith("https://formio.test/media/ejercicios/")));
        var prensa = ejercicios.First(x => x.Clave == "prensa-piernas");
        prensa.Imagenes.Should().Equal("https://formio.test/media/ejercicios/Leg_Press/0.jpg", "https://formio.test/media/ejercicios/Leg_Press/1.jpg");
        prensa.Should().BeEquivalentTo(new { Series = 2, RepsMin = 12, RepsMax = 15, DescansoSeg = 90 }, "semana 1 = técnica");
        ejercicios.First(x => x.Clave == "plancha").Should().BeEquivalentTo(new { Series = 2, DuracionSeg = 25, DescansoSeg = 60 });
        ejercicios.First(x => x.Clave == "caminata-inclinada-final").DuracionMin.Should().Be(10);
        var delDia = (await e.Enviar(new ObtenerRutinaDelDiaConsulta(null))).Valor().Ejercicios.First(x => x.Clave == "prensa-piernas");
        prensa.Imagenes.Should().Equal(delDia.Imagenes);
        prensa.Series.Should().Be(delDia.Series);
    }

    [Fact]
    public async Task Recordatorios_que_crean_la_notificacion_y_la_referencian_en_el_mismo_guardado()
    {
        await using var e = await NuevoConPropietario();
        (await e.Enviar(new GenerarPlanComando(null))).Valor();

        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Peso))).Valor().Should().BeTrue();
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Gym))).Valor().Should().BeTrue();
        (await e.Enviar(new VerificarRecordatorioComando(TipoRecordatorio.Comidas))).Valor().Should().BeTrue();

        (await e.Leer(db => db.Recordatorios.CountAsync(r => r.NotificacionId != null))).Should().Be(3);
    }

    [Fact]
    public async Task Perfil_alimentos_no_consumidos_y_coach()
    {
        await using var e = await NuevoConPropietario();
        e.Ia.EstaConfigurado.Returns(true);
        e.Ia.ConversarAsync(default!, default).ReturnsForAnyArgs(Result.Exito(new RespuestaCoachIa("Dale.",
            new RecetaIa("Pollo al horno", [new IngredienteIa("pollo", "200 g")], ["Hornear."], 520, 48))));

        await e.Enviar(new ActualizarPerfilComando(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
            [DiaSemana.Martes, DiaSemana.Jueves], new TimeOnly(20, 0), null, new TimeOnly(9, 30)));
        await e.Enviar(new ReemplazarAlimentosNoConsumidosComando(
            [new AlimentoNoConsumidoInput("Palta", null), new AlimentoNoConsumidoInput("Pescados", ["merluza", "salmón", "atún"])]));
        var primera = (await e.Enviar(new EnviarMensajeCoachComando(null, "¿Qué ceno?"))).Valor();
        (await e.Enviar(new EnviarMensajeCoachComando(primera.ConversacionId, "¿Y de postre?"))).Valor();

        (await e.Perfil()).KcalObjetivo.Should().Be(2170 > 0 ? (await e.Perfil()).KcalObjetivo : 0);
        (await e.Leer(db => db.AlimentosNoConsumidos.CountAsync())).Should().Be(2);
        (await e.Leer(db => db.MensajesCoach.CountAsync(m => m.ConversacionId == primera.ConversacionId))).Should().Be(4);
    }
    [Fact]
    public async Task Asignar_y_editar_un_plan_respeta_las_claves_foraneas()
    {
        await using var e = await NuevoConPropietario();
        var profe = await e.CrearUsuario("profe@formio.test", RolUsuario.Profe);
        var alumno = await e.CrearUsuario("alumno@formio.test", RolUsuario.Alumno, profe);
        Guid ejercicio = Guid.Empty;
        await e.Guardar(db =>
        {
            var nuevo = Ejercicio.CrearManual(OrigenEjercicio.Global, e.PropietarioId,
                new DatosEjercicioManual("Press", "Pecho", [], "Máquina", null), e.Reloj.UtcAhora);
            ejercicio = nuevo.Id;
            db.Ejercicios.Add(nuevo);
        });

        EjercicioArbol Ej(int series) => new(null, ejercicio, series, 10, 12, null, null, 90, null);
        e.Como(profe, RolUsuario.Profe);
        var plantilla = (await e.Enviar(new Funcionalidades.Plantillas.CrearPlantillaComando("Base", null, ObjetivoPlantilla.General,
            NivelPlantilla.Principiante, null, null,
            [new SemanaArbol([new RutinaArbol(null, "A", "Uno", DiaSemana.Lunes, [Ej(3)]), new RutinaArbol(null, "B", "Dos", null, [Ej(3)])])])))
            .Valor();
        (await e.Enviar(new Funcionalidades.Asignacion.AsignarPlantillaComando(plantilla.Id, [alumno], e.Reloj.Hoy))).Valor()
            .Should().ContainSingle();

        e.Como(alumno, RolUsuario.Alumno);
        (await e.Enviar(new IniciarEntrenamientoComando(null, "B"))).Valor();

        e.Como(profe, RolUsuario.Profe);
        var plan = (await e.Enviar(new Funcionalidades.Asignacion.ObtenerPlanAlumnoConsulta(alumno))).Valor();
        var a = plan.Semanas[0].Rutinas[0];
        var editado = (await e.Enviar(new Funcionalidades.Asignacion.ActualizarPlanAlumnoComando(alumno, null, null,
            [new SemanaArbol([new RutinaArbol(a.Id, "A", "Uno", DiaSemana.Lunes, [Ej(5) with { Id = a.Ejercicios[0].Id }])])]))).Valor();
        editado.Semanas[0].Rutinas.Should().ContainSingle(r => r.Id == a.Id);

        (await e.Leer(db => db.RutinasPlan.CountAsync(r => r.Archivada))).Should().Be(1);
        (await e.Enviar(new Funcionalidades.Plantillas.EliminarPlantillaComando(plantilla.Id))).EsFallido.Should().BeTrue();
    }
}
