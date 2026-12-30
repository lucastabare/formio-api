using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Formio.Api.Configuracion;
using Formio.Api.Controllers;
using Formio.Api.Middlewares;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Persistencia;
using Formio.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Formio.Application.UnitTests;

/// <summary>
/// La API real (controllers, policies, middleware de estado de usuario) sobre un TestServer con EF InMemory y dobles de
/// lo externo. Los tokens se emiten con el generador real para no pasar por el rate limit del login.
/// </summary>
public sealed record Respuesta(int Estado, string? Codigo, JsonElement Data, string Texto)
{
    public override string ToString() => $"{Estado} {Codigo}: {Texto}";
}

public sealed class ServidorPrueba : IAsyncDisposable
{
    public const string Password = "Clave-segura-1";

    private readonly WebApplication app;

    private ServidorPrueba(WebApplication app, HttpClient cliente, RelojFijo reloj)
    {
        this.app = app;
        Cliente = cliente;
        Reloj = reloj;
    }

    public HttpClient Cliente { get; }

    /// <summary>Para pedidos que necesitan armar la conexión a mano (IP remota del proxy).</summary>
    public TestServer Servidor => app.GetTestServer();

    public IServiceProvider Servicios => app.Services;

    public RelojFijo Reloj { get; }

    public static async Task<ServidorPrueba> CrearAsync()
    {
        // El JwtBearer valida el vencimiento con la hora real: el reloj del servidor de prueba es la hora actual de Córdoba.
        var reloj = new RelojFijo(DateTime.UtcNow.AddHours(-3));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();

        var jwt = new OpcionesJwt { Secreto = new string('k', 48) };
        var baseDatos = Guid.NewGuid().ToString();
        builder.Services.AgregarApplication();
        builder.Services.AddDbContext<FormioDbContext>(o => o
            .UseInMemoryDatabase(baseDatos)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        builder.Services.AddScoped<IFormioDbContext>(sp => sp.GetRequiredService<FormioDbContext>());
        builder.Services.AddSingleton<IReloj>(reloj);
        builder.Services.AddSingleton(Substitute.For<IClienteIa>());
        builder.Services.AddSingleton(Substitute.For<ILectura>());
        builder.Services.AddSingleton(Substitute.For<IAlmacenObjetos>());
        builder.Services.AddSingleton(Substitute.For<IEspera>());
        builder.Services.AddSingleton(Substitute.For<IImportacionesEjercicios>());
        builder.Services.AddSingleton(Substitute.For<IExerciseMediaProvider>());
        builder.Services.AddSingleton<IProcesadorImagenes>(new Infrastructure.Almacenamiento.ProcesadorImagenes());
        builder.Services.AddSingleton<IHasherPassword>(new HasherPrueba());
        builder.Services.AddSingleton(jwt);
        builder.Services.AddSingleton<IGeneradorTokens, GeneradorTokensJwt>();
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(FormioBaseController).Assembly)
            .AddJsonOptions(o => ConfiguracionJson.Aplicar(o.JsonSerializerOptions));
        builder.Services.AgregarSeguridadApi(jwt);

        var app = builder.Build();
        app.UseMiddleware<ManejadorExcepcionesMiddleware>();
        app.UsarSeguridadApi();
        app.MapControllers();
        await app.StartAsync();

        return new ServidorPrueba(app, app.GetTestClient(), reloj);
    }

    /// <summary>Crea un usuario (con perfil si es alumno). Sin <paramref name="temporal"/>, la contraseña ya está elegida.</summary>
    public async Task<Guid> CrearUsuario(string email, Guid? profeId = null, bool temporal = false, bool activo = true, params RolUsuario[] roles)
    {
        await using var alcance = app.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        var usuario = Usuario.Alta("Nombre", email.Split('@')[0], email, null, HasherPrueba.Prefijo + Password, roles[0], profeId, null,
            Reloj.UtcAhora.AddSeconds(await db.Usuarios.CountAsync()));
        foreach (var rol in roles.Skip(1))
        {
            usuario.AgregarRol(rol);
        }

        if (!temporal)
        {
            usuario.ActualizarPassword(HasherPrueba.Prefijo + Password);
        }

        if (!activo)
        {
            usuario.Desactivar(Reloj.UtcAhora);
        }

        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();
        if (roles.Contains(RolUsuario.Alumno))
        {
            db.Perfiles.Add(Perfil.Crear(usuario.Id));
            await db.SaveChangesAsync();
        }

        return usuario.Id;
    }

    public async Task<string> Token(Guid usuarioId)
    {
        await using var alcance = app.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        var usuario = await db.Usuarios.Include(u => u.Roles).SingleAsync(u => u.Id == usuarioId);
        return alcance.ServiceProvider.GetRequiredService<IGeneradorTokens>().GenerarAcceso(usuario).Token;
    }

    public async Task<HttpResponseMessage> Pedir(HttpMethod metodo, string ruta, Guid? como = null, object? cuerpo = null, string? token = null)
    {
        using var mensaje = new HttpRequestMessage(metodo, ruta);
        token ??= como is { } id ? await Token(id) : null;
        if (token is not null)
        {
            mensaje.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (cuerpo is not null)
        {
            mensaje.Content = JsonContent.Create(cuerpo);
        }

        return await Cliente.SendAsync(mensaje);
    }

    public static async Task<Respuesta> Leer(HttpResponseMessage respuesta)
    {
        var texto = await respuesta.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new Respuesta((int)respuesta.StatusCode, null, default, texto);
        }

        var json = JsonDocument.Parse(texto).RootElement;
        var codigo = json.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
            ? error.GetProperty("code").GetString()
            : null;
        var data = json.TryGetProperty("data", out var d) ? d.Clone() : default;
        return new Respuesta((int)respuesta.StatusCode, codigo, data, texto);
    }

    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }

    private sealed class HasherPrueba : IHasherPassword
    {
        public const string Prefijo = "hash:";

        public string Hashear(string password) => Prefijo + password;

        public bool Verificar(string password, string hash) => hash == Prefijo + password;
    }
}
