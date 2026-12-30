using FluentAssertions;
using Formio.Application.Funcionalidades.Plan;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Formio.Application.UnitTests;

/// <summary>Dashboard, ficha (consultas de la app "como el alumno") y notas privadas.</summary>
public sealed class SeguimientoTests : IAsyncLifetime
{
    private ServidorPrueba servidor = null!;
    private Guid admin;
    private Guid profe;
    private Guid otroProfe;
    private Guid alumno;
    private Guid alumnoAjeno;
    private Guid press;

    public async Task InitializeAsync()
    {
        servidor = await ServidorPrueba.CrearAsync();
        admin = await servidor.CrearUsuario("admin@formio.test", roles: [RolUsuario.Admin, RolUsuario.Alumno]);
        profe = await servidor.CrearUsuario("profe@formio.test", roles: RolUsuario.Profe);
        otroProfe = await servidor.CrearUsuario("otro@formio.test", roles: RolUsuario.Profe);
        alumno = await servidor.CrearUsuario("alumno@formio.test", profe, roles: RolUsuario.Alumno);
        alumnoAjeno = await servidor.CrearUsuario("ajeno@formio.test", otroProfe, roles: RolUsuario.Alumno);

        await using var alcance = servidor.Servicios.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        var ejercicio = Ejercicio.CrearManual(OrigenEjercicio.Global, admin, new DatosEjercicioManual("Press", "Pecho", [], null, null), servidor.Reloj.UtcAhora);
        press = ejercicio.Id;
        db.Ejercicios.Add(ejercicio);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await servidor.DisposeAsync();

    [Fact]
    public async Task El_dashboard_del_profe_muestra_solo_sus_alumnos_y_lo_que_necesita_atencion()
    {
        // Plan de 2 semanas que empezó hace 8 semanas: terminado y sin entrenar desde el inicio.
        var inicio = ObtenerPlanSemanalHandler.Lunes(servidor.Reloj.Hoy.AddDays(-56));
        var plantilla = await Plantilla(profe);
        (await Leer(HttpMethod.Post, $"/api/plantillas/{plantilla}/asignar", profe, new { alumnoIds = new[] { alumno }, fechaInicio = inicio }))
            .Estado.Should().Be(200);
        await Guardar(alumnoAjeno, db => db.Pesajes.Add(Pesaje.Registrar(servidor.Reloj.Ahora, 80m, null)));
        await Guardar(alumno, db => db.Logros.Add(Logro.Crear(TipoLogro.KgBajado, "Bajaste 5 kg", "¡Bien!", 5, servidor.Reloj.UtcAhora)));

        var dashboard = await Leer(HttpMethod.Get, "/api/seguimiento/dashboard", profe);
        dashboard.Estado.Should().Be(200, dashboard.Texto);
        var data = dashboard.Data;
        data.GetProperty("alumnosActivos").GetInt32().Should().Be(1);
        data.GetProperty("sinPesajeHoy").EnumerateArray().Select(a => a.GetProperty("id").GetGuid()).Should().Equal(alumno);
        var sinEntrenar = data.GetProperty("sinEntrenar")[0];
        sinEntrenar.GetProperty("alumno").GetProperty("id").GetGuid().Should().Be(alumno);
        sinEntrenar.GetProperty("diasSinEntrenar").GetInt32().Should().BeGreaterThanOrEqualTo(56);
        data.GetProperty("planesTerminados")[0].GetProperty("plan").GetProperty("terminado").GetBoolean().Should().BeTrue();
        data.GetProperty("ultimosLogros")[0].GetProperty("titulo").GetString().Should().Be("Bajaste 5 kg");
        var porAlumno = data.GetProperty("porAlumno")[0];
        porAlumno.GetProperty("planificadas").GetInt32().Should().Be(2, "la última semana se repite: lunes y jueves");
        porAlumno.GetProperty("hechas").GetInt32().Should().Be(0);
        data.GetProperty("adherencia7d").GetProperty("pct").GetDecimal().Should().Be(0);

        var todos = await Leer(HttpMethod.Get, "/api/seguimiento/dashboard", admin);
        todos.Data.GetProperty("alumnosActivos").GetInt32().Should().Be(3, "el admin ve también al dueño y al alumno del otro profe");
        var filtrado = await Leer(HttpMethod.Get, $"/api/seguimiento/dashboard?profeId={otroProfe}", admin);
        filtrado.Data.GetProperty("alumnosActivos").GetInt32().Should().Be(1);
        filtrado.Data.GetProperty("sinPesajeHoy").GetArrayLength().Should().Be(0);

        var ignorado = await Leer(HttpMethod.Get, $"/api/seguimiento/dashboard?profeId={otroProfe}", profe);
        ignorado.Data.GetProperty("sinPesajeHoy")[0].GetProperty("id").GetGuid().Should().Be(alumno, "un profe no puede mirar a otro");

        (await Leer(HttpMethod.Get, "/api/seguimiento/dashboard", alumno)).Estado.Should().Be(403);
    }

    [Fact]
    public async Task La_ficha_usa_las_consultas_de_la_app_como_el_alumno_y_no_deja_ver_alumnos_ajenos()
    {
        var plantilla = await Plantilla(profe);
        (await Leer(HttpMethod.Post, $"/api/plantillas/{plantilla}/asignar", profe,
            new { alumnoIds = new[] { alumno }, fechaInicio = ObtenerPlanSemanalHandler.Lunes(servidor.Reloj.Hoy) })).Estado.Should().Be(200);
        var sesion = await Leer(HttpMethod.Post, "/api/entrenamientos", alumno, new { codigoRutina = "A" });
        sesion.Estado.Should().Be(201, sesion.Texto);
        var sesionId = sesion.Data.GetProperty("id").GetGuid();

        var ficha = await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/ficha", profe);
        ficha.Estado.Should().Be(200, ficha.Texto);
        ficha.Data.GetProperty("usuario").GetProperty("plan").GetProperty("nombre").GetString().Should().Be("Base");
        ficha.Data.GetProperty("gym").GetProperty("actual").GetInt32().Should().Be(0);

        var detalle = await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/entrenamientos/{sesionId}", profe);
        detalle.Estado.Should().Be(200, detalle.Texto);
        detalle.Data.GetProperty("id").GetGuid().Should().Be(sesionId);

        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumnoAjeno}/ficha", profe)).Estado.Should().Be(404);
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/entrenamientos/{sesionId}", otroProfe)).Estado.Should().Be(404);
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumnoAjeno}/entrenamientos/{sesionId}", otroProfe)).Estado.Should().Be(404,
            "la sesión es de otro alumno: la consulta corre como el alumno pedido");
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/ficha", admin)).Estado.Should().Be(200);
    }

    [Fact]
    public async Task Las_notas_son_privadas_y_las_edita_su_autor_o_el_admin()
    {
        var nota = await Leer(HttpMethod.Post, $"/api/alumnos/{alumno}/notas", profe, new { texto = "  Le molesta la rodilla.  " });
        nota.Estado.Should().Be(201, nota.Texto);
        var notaId = nota.Data.GetProperty("id").GetGuid();
        nota.Data.GetProperty("texto").GetString().Should().Be("Le molesta la rodilla.");
        nota.Data.GetProperty("autor").GetProperty("id").GetGuid().Should().Be(profe);

        (await Leer(HttpMethod.Post, $"/api/alumnos/{alumno}/notas", profe, new { texto = " " })).Estado.Should().Be(400);
        (await Leer(HttpMethod.Post, $"/api/alumnos/{alumno}/notas", profe, new { texto = new string('x', 4001) })).Estado.Should().Be(400);
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/notas", otroProfe)).Estado.Should().Be(404);
        (await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/notas", alumno)).Estado.Should().Be(403, "el alumno nunca ve las notas");

        var deAdmin = await Leer(HttpMethod.Post, $"/api/alumnos/{alumno}/notas", admin, new { texto = "Revisar plan en marzo" });
        var deAdminId = deAdmin.Data.GetProperty("id").GetGuid();
        (await Leer(HttpMethod.Put, $"/api/alumnos/{alumno}/notas/{deAdminId}", profe, new { texto = "Cambio" }))
            .Should().Match<Respuesta>(r => r.Estado == 403 && r.Codigo == "SIN_PERMISO");
        (await Leer(HttpMethod.Put, $"/api/alumnos/{alumno}/notas/{notaId}", admin, new { texto = "Rodilla: evitar estocadas" }))
            .Data.GetProperty("fechaModificacion").ValueKind.Should().Be(System.Text.Json.JsonValueKind.String);

        var lista = await Leer(HttpMethod.Get, $"/api/alumnos/{alumno}/notas", profe);
        lista.Data.GetArrayLength().Should().Be(2);
        lista.Data.EnumerateArray().Single(n => n.GetProperty("id").GetGuid() == deAdminId).GetProperty("editable").GetBoolean().Should().BeFalse();

        (await Leer(HttpMethod.Delete, $"/api/alumnos/{alumno}/notas/{notaId}", profe)).Estado.Should().Be(200);
        (await Leer(HttpMethod.Delete, $"/api/alumnos/{alumno}/notas/{notaId}", profe)).Codigo.Should().Be("NOTA_NO_ENCONTRADA");
    }

    private async Task<Respuesta> Leer(HttpMethod metodo, string ruta, Guid como, object? cuerpo = null) =>
        await ServidorPrueba.Leer(await servidor.Pedir(metodo, ruta, como, cuerpo));

    private async Task Guardar(Guid como, Action<FormioDbContext> cambios)
    {
        await using var alcance = servidor.Servicios.CreateAsyncScope();
        alcance.ServiceProvider.GetRequiredService<Comunes.ContextoUsuario>().Establecer(como, [RolUsuario.Alumno]);
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        cambios(db);
        await db.SaveChangesAsync();
    }

    /// <summary>"Base": 2 semanas, A los lunes y B los jueves.</summary>
    private async Task<Guid> Plantilla(Guid como)
    {
        object Rutina(string letra, string dia) => new
        {
            letra, nombre = $"Rutina {letra}", diaSugerido = dia,
            ejercicios = new[] { new { ejercicioId = press, series = 3, repsMin = 10, repsMax = 12, descansoSeg = 90 } }
        };
        object Semana() => new { rutinas = new[] { Rutina("A", "lunes"), Rutina("B", "jueves") } };
        var respuesta = await Leer(HttpMethod.Post, "/api/plantillas", como,
            new { nombre = "Base", objetivo = "general", nivel = "principiante", semanas = new[] { Semana(), Semana() } });
        respuesta.Estado.Should().Be(201, respuesta.Texto);
        return respuesta.Data.GetProperty("id").GetGuid();
    }
}
