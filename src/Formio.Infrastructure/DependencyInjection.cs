using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Coach;
using Formio.Infrastructure.Almacenamiento;
using Formio.Infrastructure.Arranque;
using Formio.Infrastructure.Configuracion;
using Formio.Infrastructure.Ejercicios;
using Formio.Infrastructure.Ia;
using Formio.Infrastructure.Jobs;
using Formio.Infrastructure.Persistencia;
using Formio.Infrastructure.Seguridad;
using Hangfire;
using Hangfire.Storage.MySql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Minio;
using MySqlConnector;

namespace Formio.Infrastructure;

public static class DependencyInjection
{
    public static readonly MySqlServerVersion VersionMySql = new(new Version(8, 4, 0));

    public static IServiceCollection AgregarInfrastructure(this IServiceCollection services, IConfiguration configuracion)
    {
        var cadena = NormalizarCadena(Secretos.Leer(configuracion, Secretos.DbConnectionString)!);
        services.AddSingleton(new CadenaConexion(cadena));
        // SplitQuery: los Include de colecciones (plan → rutinas → ejercicios) van en consultas separadas en vez de un JOIN
        // cartesiano (y sin el MultipleCollectionIncludeWarning). Una consulta puntual puede volver con AsSingleQuery().
        services.AddDbContext<FormioDbContext>(o => o.UseMySql(cadena, VersionMySql, m => m
            .EnableRetryOnFailure(3)
            .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
        services.AddScoped<IFormioDbContext>(sp => sp.GetRequiredService<FormioDbContext>());
        services.AddScoped<ILectura, Lectura>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IReloj, Reloj>();

        var jwt = configuracion.GetSection(OpcionesJwt.Seccion).Get<OpcionesJwt>() ?? new OpcionesJwt();
        jwt.Secreto = Secretos.Leer(configuracion, Secretos.JwtSecret)!;
        services.AddSingleton(jwt);
        services.AddSingleton<IHasherPassword, HasherBcrypt>();
        services.AddSingleton<IGeneradorTokens, GeneradorTokensJwt>();

        var coach = configuracion.GetSection(OpcionesCoach.Seccion).Get<OpcionesCoach>() ?? new OpcionesCoach();
        if (int.TryParse(configuracion[OpcionesCoach.Variable], out var limite) && limite > 0)
        {
            coach.LimiteDiario = limite;
        }

        services.RemoveAll<OpcionesCoach>();
        services.AddSingleton(coach);

        var ia = configuracion.GetSection("Ia").Get<OpcionesIa>() ?? new OpcionesIa();
        ia.Url = Secretos.Leer(configuracion, Secretos.IaUrl);
        ia.ApiKey = Secretos.Leer(configuracion, Secretos.IaApiKey);
        services.AddSingleton(ia);
        services.AddHttpClient<IClienteIa, ClienteTallerYaIa>(http =>
        {
            if (ia.EstaConfigurado)
            {
                http.BaseAddress = new Uri(ia.Url!.TrimEnd('/') + "/");
            }

            http.Timeout = TimeSpan.FromSeconds(ia.TimeoutSeg);
        });

        services.AddHttpClient<IExerciseMediaProvider, FreeExerciseDbProvider>(http =>
        {
            http.BaseAddress = new Uri(FreeExerciseDbProvider.UrlBase);
            http.Timeout = TimeSpan.FromSeconds(60);
        });

        var minio = configuracion.GetSection(OpcionesMinio.Seccion).Get<OpcionesMinio>() ?? new OpcionesMinio();
        minio.Endpoint = Secretos.Leer(configuracion, Secretos.MinioEndpoint);
        minio.AccessKey = Secretos.Leer(configuracion, Secretos.MinioAccessKey);
        minio.SecretKey = Secretos.Leer(configuracion, Secretos.MinioSecretKey);
        services.AddSingleton(minio);
        if (minio.EstaConfigurado)
        {
            services.AddSingleton<IMinioClient>(_ => new MinioClient()
                .WithEndpoint(minio.Endpoint)
                .WithCredentials(minio.AccessKey, minio.SecretKey)
                .WithSSL(minio.UsarSsl)
                .Build());
            services.AddSingleton<IAlmacenObjetos, AlmacenMinio>();
        }
        else
        {
            services.AddSingleton<IAlmacenObjetos, AlmacenNoConfigurado>();
        }

        services.AddHangfire(c => c
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseStorage(new MySqlStorage(cadena, new MySqlStorageOptions
            {
                TablesPrefix = "Hangfire",
                QueuePollInterval = TimeSpan.FromSeconds(15),
                JobExpirationCheckInterval = TimeSpan.FromHours(1),
                PrepareSchemaIfNecessary = true
            })));
        services.AddHangfireServer(o =>
        {
            o.ServerName = $"formio-{Environment.MachineName}";
            o.WorkerCount = 2;
        });
        services.AddScoped<JobsFormio>();
        services.AddScoped<IImportacionesEjercicios, ImportacionesHangfire>();
        services.AddSingleton<IEspera, Espera>();
        services.AddSingleton<IProcesadorImagenes, ProcesadorImagenes>();

        services.AddHostedService<SembradorPropietario>();
        return services;
    }

    public static string NormalizarCadena(string cadena) =>
        new MySqlConnectionStringBuilder(cadena) { AllowUserVariables = true, GuidFormat = MySqlGuidFormat.Char36 }.ConnectionString;
}
