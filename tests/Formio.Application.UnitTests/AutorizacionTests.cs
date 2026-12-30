using System.Text.Json;
using Formio.Application.Comunes;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace Formio.Application.UnitTests;

/// <summary>Matriz de autorización sobre la API real (policies, middleware de estado de usuario y visibilidad).</summary>
public sealed class AutorizacionTests : IAsyncLifetime
{
    private ServidorPrueba s = null!;
    private Guid admin;
    private Guid profeA;
    private Guid profeB;
    private Guid alumnoA;
    private Guid alumnoB;

    public async Task InitializeAsync()
    {
        s = await ServidorPrueba.CrearAsync();
        admin = await s.CrearUsuario("admin@formio.test", roles: [RolUsuario.Admin, RolUsuario.Alumno]);
        profeA = await s.CrearUsuario("profe.a@formio.test", roles: [RolUsuario.Profe]);
        profeB = await s.CrearUsuario("profe.b@formio.test", roles: [RolUsuario.Profe]);
        alumnoA = await s.CrearUsuario("alumno.a@formio.test", profeA, roles: [RolUsuario.Alumno]);
        alumnoB = await s.CrearUsuario("alumno.b@formio.test", profeB, roles: [RolUsuario.Alumno]);
    }

    public async Task DisposeAsync() => await s.DisposeAsync();

    private async Task<Respuesta> Get(string ruta, Guid? como) =>
        await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, ruta, como));

    [Fact]
    public async Task Sin_token_responde_401()
    {
        (await Get("/api/usuarios", null)).Should().Match<Respuesta>(r => r.Estado == 401 && r.Codigo == CodigosError.NoAutenticado);
        (await Get("/api/notificaciones/no-leidas/cantidad", null)).Estado.Should().Be(401);
    }

    [Fact]
    public async Task El_alumno_no_entra_a_endpoints_de_profe_ni_de_admin()
    {
        (await Get("/api/usuarios", alumnoA)).Should().Match<Respuesta>(r => r.Estado == 403 && r.Codigo == CodigosError.SinPermiso);
        (await Get($"/api/usuarios/{alumnoA}", alumnoA)).Estado.Should().Be(403);
        (await Get("/api/admin/ejercicios/importar/ultima", alumnoA)).Codigo.Should().Be(CodigosError.SinPermiso);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, "/api/usuarios/alumnos", alumnoA,
            new { nombre = "X", apellido = "Y", email = "x@formio.test" }))).Estado.Should().Be(403);

        (await Get("/api/notificaciones/no-leidas/cantidad", alumnoA)).Estado.Should().Be(200);
    }

    [Fact]
    public async Task El_profe_no_usa_endpoints_de_la_app_ni_de_admin()
    {
        (await Get("/api/notificaciones/no-leidas/cantidad", profeA)).Codigo.Should().Be(CodigosError.SinPermiso);
        (await Get("/api/usuarios?rol=profe", profeA)).Codigo.Should().Be(CodigosError.SinPermiso);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, "/api/usuarios/profes", profeA,
            new { nombre = "X", apellido = "Y", email = "x@formio.test" }))).Codigo.Should().Be(CodigosError.SinPermiso);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Put, $"/api/usuarios/{alumnoA}/profe", profeA,
            new { profeId = profeB }))).Codigo.Should().Be(CodigosError.SinPermiso);
        (await Get("/api/admin/ejercicios/importar/ultima", profeA)).Codigo.Should().Be(CodigosError.SinPermiso);
    }

    [Fact]
    public async Task El_profe_ve_solo_a_sus_alumnos()
    {
        var lista = await Get("/api/usuarios", profeA);
        lista.Estado.Should().Be(200);
        lista.Data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(alumnoA);

        (await Get($"/api/usuarios/{alumnoA}", profeA)).Estado.Should().Be(200);
        (await Get($"/api/usuarios/{alumnoB}", profeA)).Should().Match<Respuesta>(r => r.Estado == 404 && r.Codigo == CodigosError.UsuarioNoEncontrado);
        (await Get($"/api/usuarios/{profeB}", profeA)).Estado.Should().Be(404);

        foreach (var accion in new[] { "desactivar", "activar", "resetear-password" })
        {
            (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, $"/api/usuarios/{alumnoB}/{accion}", profeA))).Estado.Should().Be(404);
        }

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Put, $"/api/usuarios/{alumnoB}", profeA,
            new { nombre = "X", apellido = "Y", email = "alumno.b@formio.test" }))).Estado.Should().Be(404);
    }

    [Fact]
    public async Task El_admin_ve_todo_y_filtra_por_profe()
    {
        var alumnos = await Get("/api/usuarios", admin);
        alumnos.Data.GetProperty("total").GetInt32().Should().Be(3, "el admin dueño también es alumno");
        var deB = await Get($"/api/usuarios?profeId={profeB}", admin);
        deB.Data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(alumnoB);

        var profes = await Get("/api/usuarios?rol=profe", admin);
        profes.Data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("cantidadAlumnos").GetInt32()).Should().Equal(1, 1);
        (await Get($"/api/usuarios/{alumnoB}", admin)).Data.GetProperty("profe").GetProperty("id").GetGuid().Should().Be(profeB);
    }

    [Fact]
    public async Task Un_usuario_desactivado_queda_afuera_aunque_tenga_un_token_vigente()
    {
        var token = await s.Token(alumnoA);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/notificaciones/no-leidas/cantidad", token: token))).Estado.Should().Be(200);

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, $"/api/usuarios/{alumnoA}/desactivar", profeA))).Estado.Should().Be(200);

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/notificaciones/no-leidas/cantidad", token: token)))
            .Should().Match<Respuesta>(r => r.Estado == 401 && r.Codigo == CodigosError.UsuarioDesactivado);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, "/api/auth/login", cuerpo: new { email = "alumno.a@formio.test", password = ServidorPrueba.Password })))
            .Should().Match<Respuesta>(r => r.Estado == 401 && r.Codigo == CodigosError.UsuarioDesactivado);

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, $"/api/usuarios/{alumnoA}/activar", profeA))).Estado.Should().Be(200);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/notificaciones/no-leidas/cantidad", token: token))).Estado.Should().Be(200);
    }

    [Fact]
    public async Task Con_contrasena_temporal_solo_puede_cambiarla()
    {
        var nuevo = await s.CrearUsuario("temporal@formio.test", profeA, temporal: true, roles: [RolUsuario.Alumno]);
        var login = await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, "/api/auth/login",
            cuerpo: new { email = "temporal@formio.test", password = ServidorPrueba.Password }));
        login.Estado.Should().Be(200);
        login.Data.GetProperty("debeCambiarPassword").GetBoolean().Should().BeTrue();
        login.Data.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).Should().Equal("alumno");
        var token = login.Data.GetProperty("accessToken").GetString();

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/notificaciones/no-leidas/cantidad", token: token)))
            .Should().Match<Respuesta>(r => r.Estado == 403 && r.Codigo == CodigosError.DebeCambiarPassword);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Put, "/api/auth/yo", cuerpo: new { nombre = "A", apellido = "B" }, token: token)))
            .Codigo.Should().Be(CodigosError.DebeCambiarPassword);
        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/auth/yo", token: token))).Estado.Should().Be(200);

        var cambio = await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Post, "/api/auth/cambiar-password",
            cuerpo: new { passwordActual = ServidorPrueba.Password, passwordNueva = "nueva-clave-9" }, token: token));
        cambio.Estado.Should().Be(200);
        cambio.Data.GetProperty("debeCambiarPassword").GetBoolean().Should().BeFalse();

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/notificaciones/no-leidas/cantidad",
            token: cambio.Data.GetProperty("accessToken").GetString()))).Estado.Should().Be(200);
        _ = nuevo;
    }

    [Fact]
    public async Task Los_roles_vigentes_salen_de_la_base_y_no_del_token()
    {
        var token = await s.Token(profeA);
        await using (var alcance = s.Servicios.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<Infrastructure.Persistencia.FormioDbContext>();
            var profe = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.Include(db.Usuarios, u => u.Roles), u => u.Id == profeA);
            profe.AgregarRol(RolUsuario.Alumno);
            await db.SaveChangesAsync();
            alcance.ServiceProvider.GetRequiredService<CacheEstadoUsuarios>().Invalidar(profeA);
        }

        (await ServidorPrueba.Leer(await s.Pedir(HttpMethod.Get, "/api/notificaciones/no-leidas/cantidad", token: token))).Estado.Should().Be(200);
    }
}
