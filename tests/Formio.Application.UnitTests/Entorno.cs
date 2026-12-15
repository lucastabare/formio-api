using Formio.Application;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Persistencia;
using Formio.Infrastructure.Seguridad;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class RelojFijo : IReloj
{
    public RelojFijo(DateTime ahora) => Ahora = ahora;

    public TimeZoneInfo Zona => TimeZoneInfo.Utc;

    public DateTime Ahora { get; set; }

    public DateTime UtcAhora => Ahora.AddHours(3);

    public DateOnly Hoy => DateOnly.FromDateTime(Ahora);
}

/// <summary>Contenedor real de Application (MediatR, validadores, handlers) sobre EF InMemory y dobles de la infraestructura externa.</summary>
public sealed class Entorno : IAsyncDisposable
{
    public const string Email = "yo@formio.test";
    public const string Password = "una-clave-segura";

    /// <summary>Lunes 14/12/2026, 09:00 hora de Córdoba.</summary>
    public static readonly DateTime Lunes = new(2026, 12, 14, 9, 0, 0);

    private readonly ServiceProvider proveedor;

    public Entorno()
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarApplication();

        var baseDatos = Guid.NewGuid().ToString();
        servicios.AddDbContext<FormioDbContext>(o => o
            .UseInMemoryDatabase(baseDatos)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        servicios.AddScoped<IFormioDbContext>(sp => sp.GetRequiredService<FormioDbContext>());
        servicios.AddSingleton<IReloj>(Reloj);
        servicios.AddSingleton(Programador);
        servicios.AddSingleton(Ia);
        servicios.AddSingleton(Lectura);
        servicios.AddSingleton(Almacen);
        servicios.AddSingleton<IHasherPassword>(new HasherRapido());
        servicios.AddSingleton(new OpcionesJwt { Secreto = new string('k', 48) });
        servicios.AddSingleton<IGeneradorTokens, GeneradorTokensJwt>();

        proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public RelojFijo Reloj { get; } = new(Lunes);

    public IProgramadorJobs Programador { get; } = Substitute.For<IProgramadorJobs>();

    public IClienteIa Ia { get; } = Substitute.For<IClienteIa>();

    public ILectura Lectura { get; } = Substitute.For<ILectura>();

    public IAlmacenObjetos Almacen { get; } = Substitute.For<IAlmacenObjetos>();

    public async Task<TRespuesta> Enviar<TRespuesta>(IRequest<TRespuesta> solicitud)
    {
        await using var alcance = proveedor.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ISender>().Send(solicitud);
    }

    public async Task<T> Leer<T>(Func<FormioDbContext, Task<T>> consulta)
    {
        await using var alcance = proveedor.CreateAsyncScope();
        return await consulta(alcance.ServiceProvider.GetRequiredService<FormioDbContext>());
    }

    public async Task Guardar(Action<FormioDbContext> cambios)
    {
        await using var alcance = proveedor.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<FormioDbContext>();
        cambios(db);
        await db.SaveChangesAsync();
    }

    public Task<Perfil> Perfil() => Leer(db => db.Perfiles.SingleAsync());

    /// <summary>Crea el usuario dueño y un perfil completo: hombre, 38 años, 178 cm, objetivo 85 kg, gym lunes/miércoles/viernes 19:00.</summary>
    public async Task<Entorno> ConPropietario()
    {
        await Guardar(db =>
        {
            var usuario = Usuario.Crear(Email, HasherRapido.Prefijo + Password, Reloj.UtcAhora);
            var perfil = Domain.Entidades.Perfil.Crear(usuario.Id);
            perfil.Actualizar(new DatosPerfil(38, Sexo.Masculino, 178, NivelActividad.Ligero, 85, 0.5m,
                [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday], new TimeOnly(19, 0), DayOfWeek.Saturday, new TimeOnly(10, 0)));
            perfil.LimpiarEventos();
            db.Usuarios.Add(usuario);
            db.Perfiles.Add(perfil);
        });
        return this;
    }

    public ValueTask DisposeAsync() => proveedor.DisposeAsync();

    /// <summary>BCrypt con factor 12 hace lentos los tests; acá alcanza con un hash trivial.</summary>
    private sealed class HasherRapido : IHasherPassword
    {
        public const string Prefijo = "hash:";

        public string Hashear(string password) => Prefijo + password;

        public bool Verificar(string password, string hash) => hash == Prefijo + password;
    }
}

public static class ExtensionesResultado
{
    public static T Valor<T>(this Result<T> resultado)
    {
        resultado.EsExitoso.Should().BeTrue(resultado.EsExitoso ? string.Empty : $"{resultado.Error.Codigo}: {resultado.Error.Mensaje}");
        return resultado.Value;
    }
}
