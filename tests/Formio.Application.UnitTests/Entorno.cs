using Formio.Application;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Persistencia;
using Formio.Infrastructure.Seguridad;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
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

public enum BaseDeTest
{
    /// <summary>EF InMemory: rápido, pero no valida claves foráneas.</summary>
    InMemory,

    /// <summary>SQLite en memoria con <c>foreign_keys=ON</c> y el esquema del modelo de EF: detecta inserts fuera de orden.</summary>
    Sqlite
}

/// <summary>
/// SQLite no ordena ni agrega columnas <c>decimal</c> (MySQL sí): solo en los tests con SQLite se guardan como
/// <c>double</c>. Las claves, relaciones y tablas son las del modelo real.
/// </summary>
public sealed class DecimalesParaSqlite(ModelCustomizerDependencies dependencias) : RelationalModelCustomizer(dependencias)
{
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);
        foreach (var propiedad in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            if (propiedad.ClrType == typeof(decimal))
            {
                propiedad.SetValueConverter(new ValueConverter<decimal, double>(v => (double)v, v => (decimal)v));
            }
            else if (propiedad.ClrType == typeof(decimal?))
            {
                propiedad.SetValueConverter(new ValueConverter<decimal?, double?>(v => (double?)v, v => (decimal?)v));
            }
        }
    }
}

/// <summary>Contenedor real de Application (MediatR, validadores, handlers) sobre EF y dobles de la infraestructura externa.</summary>
public sealed class Entorno : IAsyncDisposable
{
    public const string Email = "yo@formio.test";
    public const string Password = "una-clave-segura";

    /// <summary>Lunes 14/12/2026, 09:00 hora de Córdoba.</summary>
    public static readonly DateTime Lunes = new(2026, 12, 14, 9, 0, 0);

    private readonly ServiceProvider proveedor;
    private readonly SqliteConnection? conexion;

    public Entorno(BaseDeTest baseDeTest = BaseDeTest.InMemory)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarApplication();

        if (baseDeTest == BaseDeTest.Sqlite)
        {
            // La base vive mientras la conexión esté abierta: una por Entorno.
            conexion = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
            conexion.Open();
            servicios.AddDbContext<FormioDbContext>(o => o
                .UseSqlite(conexion, b => b.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .ReplaceService<IModelCustomizer, DecimalesParaSqlite>());
        }
        else
        {
            var baseDatos = Guid.NewGuid().ToString();
            servicios.AddDbContext<FormioDbContext>(o => o
                .UseInMemoryDatabase(baseDatos)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        }

        servicios.AddScoped<IFormioDbContext>(sp => sp.GetRequiredService<FormioDbContext>());
        servicios.AddSingleton<IReloj>(Reloj);
        servicios.AddSingleton(Programador);
        servicios.AddSingleton(Ia);
        servicios.AddSingleton(Lectura);
        servicios.AddSingleton(Almacen);
        servicios.AddSingleton(Espera);
        servicios.AddSingleton(Importaciones);
        servicios.AddSingleton(Catalogo);
        servicios.AddSingleton<IHasherPassword>(new HasherRapido());
        servicios.AddSingleton(new OpcionesJwt { Secreto = new string('k', 48) });
        servicios.AddSingleton<IGeneradorTokens, GeneradorTokensJwt>();

        proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        if (conexion is not null)
        {
            using var alcance = proveedor.CreateScope();
            alcance.ServiceProvider.GetRequiredService<FormioDbContext>().Database.EnsureCreated();
        }
    }

    public RelojFijo Reloj { get; } = new(Lunes);

    public IProgramadorJobs Programador { get; } = Substitute.For<IProgramadorJobs>();

    public IClienteIa Ia { get; } = Substitute.For<IClienteIa>();

    public ILectura Lectura { get; } = Substitute.For<ILectura>();

    public IAlmacenObjetos Almacen { get; } = Substitute.For<IAlmacenObjetos>();

    public IEspera Espera { get; } = Substitute.For<IEspera>();

    public IImportacionesEjercicios Importaciones { get; } = Substitute.For<IImportacionesEjercicios>();

    public IExerciseMediaProvider Catalogo { get; } = Substitute.For<IExerciseMediaProvider>();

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

    public async Task Ejecutar(Func<IServiceProvider, Task> accion)
    {
        await using var alcance = proveedor.CreateAsyncScope();
        await accion(alcance.ServiceProvider);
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

    public async ValueTask DisposeAsync()
    {
        await proveedor.DisposeAsync();
        if (conexion is not null)
        {
            await conexion.DisposeAsync();
        }
    }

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
