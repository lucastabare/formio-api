using System.Text.Json;
using FluentAssertions;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Plantillas;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Formio.Infrastructure.Persistencia;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Formio.Application.UnitTests;

/// <summary>Plantillas por semanas y su asignación a alumnos, por HTTP sobre la API real.</summary>
public sealed class PlantillasYPlanesTests : IAsyncLifetime
{
    private ServidorPrueba servidor = null!;
    private Guid admin;
    private Guid profe;
    private Guid otroProfe;
    private Guid alumno;
    private Guid alumnoAjeno;
    private Guid press;
    private Guid remo;
    private Guid plancha;
    private Guid bici;

    private DateOnly Lunes => PlanSemanal(servidor.Reloj.Hoy);

    public async Task InitializeAsync()
    {
        servidor = await ServidorPrueba.CrearAsync();
        admin = await servidor.CrearUsuario("admin@formio.test", roles: [RolUsuario.Admin, RolUsuario.Alumno]);
        profe = await servidor.CrearUsuario("profe@formio.test", roles: RolUsuario.Profe);
        otroProfe = await servidor.CrearUsuario("otro@formio.test", roles: RolUsuario.Profe);
        alumno = await servidor.CrearUsuario("alumno@formio.test", profe, roles: RolUsuario.Alumno);
        alumnoAjeno = await servidor.CrearUsuario("ajeno@formio.test", otroProfe, roles: RolUsuario.Alumno);
        press = await CrearEjercicio("Press de pecho");
        remo = await CrearEjercicio("Remo sentado");
        plancha = await CrearEjercicio("Plancha");
        bici = await CrearEjercicio("Bici fija");
    }

    public async Task DisposeAsync() => await servidor.DisposeAsync();

    [Fact]
    public async Task El_profe_ve_sus_plantillas_y_las_globales_pero_no_las_de_otro_profe()
    {
        var propia = await CrearPlantilla(profe, "Fuerza 2 días");
        var ajena = await CrearPlantilla(otroProfe, "Del otro");
        var global = await CrearPlantilla(admin, "Global");

        var lista = await Leer(HttpMethod.Get, "/api/plantillas", profe);
        lista.Estado.Should().Be(200);
        var nombres = lista.Data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nombre").GetString()).ToList();
        nombres.Should().BeEquivalentTo("Fuerza 2 días", "Global");

        (await Leer(HttpMethod.Get, $"/api/plantillas/{ajena}", profe)).Estado.Should().Be(404);
        var vistaGlobal = await Leer(HttpMethod.Get, $"/api/plantillas/{global}", profe);
        vistaGlobal.Data.GetProperty("editable").GetBoolean().Should().BeFalse();
        (await Leer(HttpMethod.Put, $"/api/plantillas/{global}", profe, Cuerpo("Cambio", Semana(Rutina("A", "lunes", Ej(press))))))
            .Should().Match<Respuesta>(r => r.Estado == 403 && r.Codigo == "SIN_PERMISO");
        (await Leer(HttpMethod.Get, $"/api/plantillas/{propia}", profe)).Data.GetProperty("editable").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Un_alumno_no_entra_a_las_plantillas()
    {
        (await Leer(HttpMethod.Get, "/api/plantillas", alumno)).Should().Match<Respuesta>(r => r.Estado == 403 && r.Codigo == "SIN_PERMISO");
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/plan", alumno)).Estado.Should().Be(403);
    }

    [Fact]
    public async Task El_PUT_guarda_el_arbol_completo_o_nada_si_tiene_errores()
    {
        var id = await CrearPlantilla(profe, "Base");

        var invalido = Cuerpo("Base", Semana(Rutina("A", "lunes", new { ejercicioId = press, series = 11, repsMin = 10, repsMax = 12, descansoSeg = 700 })));
        var error = await Leer(HttpMethod.Put, $"/api/plantillas/{id}", profe, invalido);
        error.Estado.Should().Be(400);
        error.Texto.Should().Contain("semanas[0].rutinas[0].ejercicios[0].series").And.Contain("semanas[0].rutinas[0].ejercicios[0].descansoSeg");

        var sinRutinas = await Leer(HttpMethod.Put, $"/api/plantillas/{id}", profe, Cuerpo("Base", new { rutinas = Array.Empty<object>() }));
        sinRutinas.Estado.Should().Be(400);

        var guardada = await Leer(HttpMethod.Get, $"/api/plantillas/{id}", profe);
        guardada.Data.GetProperty("semanas").GetArrayLength().Should().Be(2, "el PUT con errores no cambió nada");

        var nuevo = Cuerpo("Base v2",
            Semana(Rutina("A", "lunes", Ej(press), Ej(remo)), Rutina("B", "jueves", Ej(plancha, segundos: 30))),
            Semana(Rutina("A", "lunes", Ej(press))),
            Semana(Rutina("A", "martes", Ej(bici, minutos: 20))));
        var ok = await Leer(HttpMethod.Put, $"/api/plantillas/{id}", profe, nuevo);
        ok.Estado.Should().Be(200, ok.Texto);
        ok.Data.GetProperty("nombre").GetString().Should().Be("Base v2");
        var semanas = ok.Data.GetProperty("semanas");
        semanas.GetArrayLength().Should().Be(3);
        semanas[0].GetProperty("rutinas")[1].GetProperty("ejercicios")[0].GetProperty("duracionSeg").GetInt32().Should().Be(30);
        semanas[0].GetProperty("rutinas")[0].GetProperty("ejercicios")[1].GetProperty("nombre").GetString().Should().Be("Remo sentado");
    }

    [Fact]
    public async Task Un_ejercicio_propio_de_otro_profe_no_entra_en_la_plantilla()
    {
        var ajeno = await CrearEjercicio("Secreto del otro", OrigenEjercicio.Propio, otroProfe);
        var respuesta = await Leer(HttpMethod.Post, "/api/plantillas", profe, Cuerpo("Con ajeno", Semana(Rutina("A", "lunes", Ej(ajeno)))));
        respuesta.Estado.Should().Be(400);
        respuesta.Texto.Should().Contain("ejercicioId");
    }

    [Fact]
    public async Task Duplica_semana_rutina_y_plantilla()
    {
        var id = await CrearPlantilla(profe, "Para duplicar");

        var semana = await Leer(HttpMethod.Post, $"/api/plantillas/{id}/semanas/1/duplicar", profe, new { despuesDe = 1 });
        semana.Estado.Should().Be(200, semana.Texto);
        var semanas = semana.Data.GetProperty("semanas");
        semanas.GetArrayLength().Should().Be(3);
        semanas[1].GetProperty("rutinas")[0].GetProperty("letra").GetString().Should().Be("A");
        semanas[1].GetProperty("rutinas")[0].GetProperty("id").GetGuid().Should().NotBe(semanas[0].GetProperty("rutinas")[0].GetProperty("id").GetGuid());

        var rutinaId = semanas[0].GetProperty("rutinas")[0].GetProperty("id").GetGuid();
        var rutina = await Leer(HttpMethod.Post, $"/api/plantillas/{id}/rutinas/{rutinaId}/duplicar", profe);
        rutina.Estado.Should().Be(200, rutina.Texto);
        var rutinas = rutina.Data.GetProperty("semanas")[0].GetProperty("rutinas");
        rutinas.EnumerateArray().Select(r => r.GetProperty("letra").GetString()).Should().Equal("A", "C", "B");

        var copia = await Leer(HttpMethod.Post, $"/api/plantillas/{id}/duplicar", profe, new { nombre = "Copia" });
        copia.Estado.Should().Be(201, copia.Texto);
        copia.Data.GetProperty("nombre").GetString().Should().Be("Copia");
        copia.Data.GetProperty("semanas").GetArrayLength().Should().Be(3);

        var global = await CrearPlantilla(admin, "Global");
        var propiaDeGlobal = await Leer(HttpMethod.Post, $"/api/plantillas/{global}/duplicar", profe);
        propiaDeGlobal.Estado.Should().Be(201);
        propiaDeGlobal.Data.GetProperty("global").GetBoolean().Should().BeFalse();
        propiaDeGlobal.Data.GetProperty("editable").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Asignar_copia_la_plantilla_cierra_el_plan_anterior_y_lo_usa_la_rutina_del_dia()
    {
        (await Leer(HttpMethod.Post, "/api/plan/generar", alumno, new { })).Estado.Should().Be(201);
        var plantilla = await CrearPlantilla(profe, "Dos semanas");

        var asignacion = await Leer(HttpMethod.Post, $"/api/plantillas/{plantilla}/asignar", profe,
            new { alumnoIds = new[] { alumno }, fechaInicio = Lunes });
        asignacion.Estado.Should().Be(200, asignacion.Texto);
        var planId = asignacion.Data[0].GetProperty("planId").GetGuid();
        asignacion.Data[0].GetProperty("planAnteriorId").ValueKind.Should().Be(JsonValueKind.String);

        // Editar la plantilla después no cambia el plan asignado (es una copia).
        (await Leer(HttpMethod.Put, $"/api/plantillas/{plantilla}", profe, Cuerpo("Cambiada", Semana(Rutina("A", "lunes", Ej(bici, minutos: 30))))))
            .Estado.Should().Be(200);

        var semana1 = await Leer(HttpMethod.Get, $"/api/plan/rutina-del-dia?fecha={Lunes:yyyy-MM-dd}", alumno);
        semana1.Data.GetProperty("semana").GetInt32().Should().Be(1);
        semana1.Data.GetProperty("rutina").GetProperty("codigo").GetString().Should().Be("A");
        semana1.Data.GetProperty("ejercicios").EnumerateArray().Select(e => e.GetProperty("nombre").GetString())
            .Should().Equal("Press de pecho", "Remo sentado");
        var primero = semana1.Data.GetProperty("ejercicios")[0];
        primero.GetProperty("series").GetInt32().Should().Be(4);
        primero.GetProperty("repsMin").GetInt32().Should().Be(8);
        primero.GetProperty("descansoSeg").GetInt32().Should().Be(120);
        primero.GetProperty("indicacion").GetString().Should().Be("Controlá la bajada");
        var plan = semana1.Data.GetProperty("plan");
        plan.GetProperty("nombre").GetString().Should().Be("Dos semanas");
        plan.GetProperty("origen").GetString().Should().Be("asignado");
        plan.GetProperty("cantidadSemanas").GetInt32().Should().Be(2);
        plan.GetProperty("terminado").GetBoolean().Should().BeFalse();

        // Jueves de la semana 1: la rutina B (día sugerido). Martes: descanso.
        var jueves = await Leer(HttpMethod.Get, $"/api/plan/rutina-del-dia?fecha={Lunes.AddDays(3):yyyy-MM-dd}", alumno);
        jueves.Data.GetProperty("rutina").GetProperty("codigo").GetString().Should().Be("B");
        jueves.Data.GetProperty("tipoDia").GetString().Should().Be("fuerza");
        (await Leer(HttpMethod.Get, $"/api/plan/rutina-del-dia?fecha={Lunes.AddDays(1):yyyy-MM-dd}", alumno))
            .Data.GetProperty("tipoDia").GetString().Should().Be("descanso");

        // Semana 2 tiene otra rutina; después de la última semana se repite la última y el plan queda terminado.
        var semana2 = await Leer(HttpMethod.Get, $"/api/plan/rutina-del-dia?fecha={Lunes.AddDays(7):yyyy-MM-dd}", alumno);
        semana2.Data.GetProperty("semana").GetInt32().Should().Be(2);
        semana2.Data.GetProperty("ejercicios").GetArrayLength().Should().Be(1);
        var despues = await Leer(HttpMethod.Get, $"/api/plan/rutina-del-dia?fecha={Lunes.AddDays(21):yyyy-MM-dd}", alumno);
        despues.Data.GetProperty("semana").GetInt32().Should().Be(2);
        despues.Data.GetProperty("plan").GetProperty("terminado").GetBoolean().Should().BeTrue();

        var semanal = await Leer(HttpMethod.Get, $"/api/gym/plan-semanal?fecha={Lunes:yyyy-MM-dd}", alumno);
        semanal.Data.GetProperty("dias").EnumerateArray().Select(d => d.GetProperty("tipoDia").GetString())
            .Should().Equal("fuerza", "descanso", "descanso", "fuerza", "descanso", "descanso", "descanso");

        var planDto = await Leer(HttpMethod.Get, "/api/plan", alumno);
        planDto.Data.GetProperty("id").GetGuid().Should().Be(planId);
        planDto.Data.GetProperty("origen").GetString().Should().Be("asignado");
        planDto.Data.GetProperty("rutinas").GetArrayLength().Should().Be(2);
        planDto.Data.GetProperty("rutinas")[0].GetProperty("ejercicios")[0].GetProperty("series").GetInt32().Should().Be(4);

        // El alumno no puede pisar el plan asignado con uno automático.
        (await Leer(HttpMethod.Post, "/api/plan/generar", alumno, new { })).Codigo.Should().Be("PLAN_ASIGNADO");

        var historial = await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/planes", profe);
        historial.Data.GetArrayLength().Should().Be(2);
        historial.Data[0].GetProperty("activo").GetBoolean().Should().BeTrue();
        historial.Data[1].GetProperty("origen").GetString().Should().Be("generado");
        historial.Data[1].GetProperty("fechaFin").ValueKind.Should().Be(JsonValueKind.String);

        await using var alcance = servidor.Servicios.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        (await db.PlanesEntrenamiento.CountAsync(p => p.UsuarioId == alumno && p.Activo)).Should().Be(1);
    }

    [Fact]
    public async Task El_profe_no_asigna_a_alumnos_ajenos_ni_ve_sus_planes()
    {
        var plantilla = await CrearPlantilla(profe, "Mía");
        (await Leer(HttpMethod.Post, $"/api/plantillas/{plantilla}/asignar", profe, new { alumnoIds = new[] { alumno, alumnoAjeno }, fechaInicio = Lunes }))
            .Estado.Should().Be(404);
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumnoAjeno}/plan", profe)).Estado.Should().Be(404);
        (await Leer(HttpMethod.Put, $"/api/alumnos/{alumnoAjeno}/plan", profe, new { semanas = new[] { Semana(Rutina("A", "lunes", Ej(press))) } }))
            .Estado.Should().Be(404);

        await using var alcance = servidor.Servicios.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        (await db.PlanesEntrenamiento.AnyAsync()).Should().BeFalse("la asignación es todo o nada");
    }

    [Fact]
    public async Task Editar_el_plan_del_alumno_conserva_ids_y_archiva_la_rutina_con_sesiones()
    {
        var plantilla = await CrearPlantilla(profe, "Editable");
        (await Leer(HttpMethod.Post, $"/api/plantillas/{plantilla}/asignar", profe, new { alumnoIds = new[] { alumno }, fechaInicio = Lunes }))
            .Estado.Should().Be(200);

        var plan = await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/plan", profe);
        plan.Data.GetProperty("editable").GetBoolean().Should().BeTrue();
        var semana1 = plan.Data.GetProperty("semanas")[0].GetProperty("rutinas");
        var rutinaA = semana1[0].GetProperty("id").GetGuid();
        var ejercicioA = semana1[0].GetProperty("ejercicios")[0].GetProperty("id").GetGuid();
        var rutinaB = semana1[1].GetProperty("id").GetGuid();

        // El alumno entrena la B de la semana 1.
        var sesion = await Leer(HttpMethod.Post, "/api/entrenamientos", alumno, new { fecha = servidor.Reloj.Hoy, codigoRutina = "B" });
        sesion.Estado.Should().Be(201, sesion.Texto);

        // Se queda solo con la A (más series) y se agrega una semana nueva.
        var cuerpo = new
        {
            nombre = "Editable (Juan)",
            semanas = new object[]
            {
                Semana(new
                {
                    id = rutinaA, letra = "A", nombre = "Empuje", diaSugerido = "lunes",
                    ejercicios = new object[] { new { id = ejercicioA, ejercicioId = press, series = 5, repsMin = 6, repsMax = 8, descansoSeg = 150 } }
                }),
                Semana(Rutina("A", "lunes", Ej(remo))),
                Semana(Rutina("A", "lunes", Ej(plancha, segundos: 40)))
            }
        };
        var editado = await Leer(HttpMethod.Put, $"/api/alumnos/{alumno}/plan", profe, cuerpo);
        editado.Estado.Should().Be(200, editado.Texto);
        editado.Data.GetProperty("nombre").GetString().Should().Be("Editable (Juan)");
        editado.Data.GetProperty("cantidadSemanas").GetInt32().Should().Be(3);
        var nueva = editado.Data.GetProperty("semanas")[0].GetProperty("rutinas");
        nueva.GetArrayLength().Should().Be(1);
        nueva[0].GetProperty("id").GetGuid().Should().Be(rutinaA);
        nueva[0].GetProperty("nombre").GetString().Should().Be("Empuje");
        nueva[0].GetProperty("ejercicios")[0].GetProperty("id").GetGuid().Should().Be(ejercicioA);
        nueva[0].GetProperty("ejercicios")[0].GetProperty("series").GetInt32().Should().Be(5);

        await using var alcance = servidor.Servicios.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        var archivada = await db.RutinasPlan.SingleAsync(r => r.Id == rutinaB);
        archivada.Archivada.Should().BeTrue("tiene una sesión: no se borra");
        (await db.SesionesEntrenamiento.CountAsync(s => s.RutinaId == rutinaB)).Should().Be(1);

        // La plantilla no cambió.
        var original = await Leer(HttpMethod.Get, $"/api/plantillas/{plantilla}", profe);
        original.Data.GetProperty("semanas").GetArrayLength().Should().Be(2);
        original.Data.GetProperty("asignacionesActivas").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Editar_el_plan_automatico_lo_cierra_y_crea_uno_asignado_y_no_se_elimina_una_plantilla_en_uso()
    {
        (await Leer(HttpMethod.Post, "/api/plan/generar", alumno, new { })).Estado.Should().Be(201);
        var automatico = await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/plan", profe);
        automatico.Data.GetProperty("origen").GetString().Should().Be("generado");
        automatico.Data.GetProperty("editable").GetBoolean().Should().BeFalse();
        automatico.Data.GetProperty("semanas").GetArrayLength().Should().Be(1);
        automatico.Data.GetProperty("semanas")[0].GetProperty("rutinas").GetArrayLength().Should().Be(3);

        var personalizado = await Leer(HttpMethod.Put, $"/api/alumnos/{alumno}/plan", profe,
            new { fechaInicio = Lunes, semanas = new[] { Semana(Rutina("A", "lunes", Ej(press))) } });
        personalizado.Estado.Should().Be(200, personalizado.Texto);
        personalizado.Data.GetProperty("origen").GetString().Should().Be("asignado");
        personalizado.Data.GetProperty("nombre").GetString().Should().Be("Plan personalizado");
        personalizado.Data.GetProperty("id").GetGuid().Should().NotBe(automatico.Data.GetProperty("id").GetGuid());
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/planes", profe)).Data.GetArrayLength().Should().Be(2);

        var plantilla = await CrearPlantilla(profe, "Ocupada");
        (await Leer(HttpMethod.Post, $"/api/plantillas/{plantilla}/asignar", profe, new { alumnoIds = new[] { alumno }, fechaInicio = Lunes }))
            .Estado.Should().Be(200);
        (await Leer(HttpMethod.Delete, $"/api/plantillas/{plantilla}", profe)).Codigo.Should().Be("PLANTILLA_CON_ASIGNACIONES");

        var libre = await CrearPlantilla(profe, "Libre");
        (await Leer(HttpMethod.Delete, $"/api/plantillas/{libre}", profe)).Estado.Should().Be(200);
    }

    [Fact]
    public async Task Siembra_la_plantilla_inicial_una_sola_vez_cuando_esta_el_catalogo()
    {
        await using var alcance = servidor.Servicios.CreateAsyncScope();
        var mediador = alcance.ServiceProvider.GetRequiredService<ISender>();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();

        (await mediador.Send(new SembrarPlantillaInicialComando())).Value.Should().BeFalse("todavía no está el catálogo");

        foreach (var id in EquivalenciasCatalogoPlan.IdsExternos)
        {
            db.Ejercicios.Add(Ejercicio.Crear(new DatosEjercicio(EquivalenciasCatalogoPlan.Fuente, id, id.Replace('_', ' '),
                null, null, null, null, null, null, null, null, null), servidor.Reloj.UtcAhora));
        }

        await db.SaveChangesAsync();
        (await mediador.Send(new SembrarPlantillaInicialComando())).Value.Should().BeTrue();
        (await mediador.Send(new SembrarPlantillaInicialComando())).Value.Should().BeFalse("ya existe");

        var lista = await Leer(HttpMethod.Get, "/api/plantillas?alcance=globales", profe);
        var inicial = lista.Data.GetProperty("items").EnumerateArray().Single();
        inicial.GetProperty("nombre").GetString().Should().Be(PlantillaInicialBajoImpacto.Nombre);
        inicial.GetProperty("semanas").GetInt32().Should().Be(PlantillaInicialBajoImpacto.Semanas);
        inicial.GetProperty("global").GetBoolean().Should().BeTrue();
    }

    // ---------- helpers ----------

    private static DateOnly PlanSemanal(DateOnly fecha) => ObtenerPlanSemanalHandler.Lunes(fecha);

    private async Task<Respuesta> Leer(HttpMethod metodo, string ruta, Guid como, object? cuerpo = null) =>
        await ServidorPrueba.Leer(await servidor.Pedir(metodo, ruta, como, cuerpo));

    /// <summary>Plantilla de 2 semanas: la 1 con A (lunes: press 4x8-10 + remo) y B (jueves: plancha); la 2 con A (lunes: bici).</summary>
    private async Task<Guid> CrearPlantilla(Guid como, string nombre)
    {
        var cuerpo = Cuerpo(nombre,
            Semana(
                Rutina("A", "lunes", new { ejercicioId = press, series = 4, repsMin = 8, repsMax = 10, descansoSeg = 120, indicacion = "Controlá la bajada" }, Ej(remo)),
                Rutina("B", "jueves", Ej(plancha, segundos: 30))),
            Semana(Rutina("A", "lunes", Ej(bici, minutos: 25))));
        var respuesta = await Leer(HttpMethod.Post, "/api/plantillas", como, cuerpo);
        respuesta.Estado.Should().Be(201, respuesta.Texto);
        return respuesta.Data.GetProperty("id").GetGuid();
    }

    private static object Cuerpo(string nombre, params object[] semanas) =>
        new { nombre, descripcion = "Para probar", objetivo = "general", nivel = "principiante", semanas };

    private static object Semana(params object[] rutinas) => new { rutinas };

    private static object Rutina(string letra, string dia, params object[] ejercicios) =>
        new { letra, nombre = $"Rutina {letra}", diaSugerido = dia, ejercicios };

    private static object Ej(Guid ejercicioId, int? segundos = null, int? minutos = null) =>
        segundos is not null ? new { ejercicioId, series = 3, duracionSeg = segundos, descansoSeg = 60 }
        : minutos is not null ? new { ejercicioId, series = 1, duracionMin = minutos, descansoSeg = 0 }
        : new { ejercicioId, series = 3, repsMin = 10, repsMax = 12, descansoSeg = 90 };

    private async Task<Guid> CrearEjercicio(string nombre, OrigenEjercicio origen = OrigenEjercicio.Global, Guid? creador = null)
    {
        await using var alcance = servidor.Servicios.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        var ejercicio = Ejercicio.CrearManual(origen, creador ?? admin, new DatosEjercicioManual(nombre, "Pecho", [], "Máquina", "Instrucciones"),
            servidor.Reloj.UtcAhora);
        db.Ejercicios.Add(ejercicio);
        await db.SaveChangesAsync();
        return ejercicio.Id;
    }
}
