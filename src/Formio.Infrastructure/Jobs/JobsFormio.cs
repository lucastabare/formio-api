using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Enums;
using Hangfire;
using Hangfire.Server;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Formio.Infrastructure.Jobs;

public sealed class JobsFormio(ISender mediador, IFormioDbContext db, IServiceScopeFactory fabrica, ILogger<JobsFormio> logger)
{
    public const string JobRecordatorios = "formio-recordatorios";

    /// <summary>Jobs por horario del perfil de la versión de un solo usuario: se borran al arrancar.</summary>
    public static readonly string[] JobsViejos =
    [
        "formio-recordatorios-dia", "formio-verificar-peso", "formio-verificar-gym", "formio-verificar-comidas",
        "formio-aviso-cinta", "formio-seguimiento-cinta"
    ];

    public static void Registrar(IRecurringJobManager recurrentes, TimeZoneInfo zona)
    {
        foreach (var viejo in JobsViejos)
        {
            recurrentes.RemoveIfExists(viejo);
        }

        recurrentes.AddOrUpdate<JobsFormio>(JobRecordatorios, j => j.ProcesarRecordatoriosAsync(CancellationToken.None), "*/5 * * * *",
            new RecurringJobOptions { TimeZone = zona });
    }

    /// <summary>
    /// Cada 5 minutos: para cada alumno activo con perfil, en su propio scope y con él como usuario actual, crea los
    /// recordatorios del día que falten y verifica los vencidos. Un usuario que falla no corta a los demás.
    /// </summary>
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(60)]
    public async Task ProcesarRecordatoriosAsync(CancellationToken ct)
    {
        var usuarios = await db.Usuarios.AsNoTracking()
            .Where(u => u.Activo && u.Roles.Any(r => r.Rol == RolUsuario.Alumno) && db.Perfiles.Any(p => p.UsuarioId == u.Id))
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var id in usuarios)
        {
            try
            {
                await using var alcance = fabrica.CreateAsyncScope();
                var servicios = alcance.ServiceProvider;
                var roles = await servicios.GetRequiredService<IFormioDbContext>().UsuarioRoles(id, ct);
                servicios.GetRequiredService<ContextoUsuario>().Establecer(id, roles);
                await servicios.GetRequiredService<ISender>().Send(new ProcesarRecordatoriosUsuarioComando(), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falló el procesamiento de recordatorios del usuario {UsuarioId}", id);
            }
        }
    }

    /// <summary>
    /// Importación del catálogo de ejercicios y, al terminar, re-vínculo del plan. Sin reintentos automáticos (es idempotente: se vuelve a pedir desde el
    /// endpoint admin). Si ya hay una corriendo, la segunda falla a los 10 s en vez de esperar el lock.
    /// Hangfire reemplaza <paramref name="contexto"/> y <paramref name="ct"/> (apagado del servidor) al ejecutar.
    /// </summary>
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(10)]
    public async Task ImportarEjerciciosAsync(PerformContext? contexto, CancellationToken ct)
    {
        var resultado = await mediador.Send(new ImportarEjerciciosComando(contexto?.BackgroundJob.Id), ct);
        if (resultado.EsFallido)
        {
            throw new InvalidOperationException(resultado.Error.Mensaje);
        }

        // Con el catálogo al día, vincula el plan (por si se generó antes de importar). Idempotente.
        await mediador.Send(new VincularPlanConCatalogoComando(), ct);
        await mediador.Send(new Application.Funcionalidades.Plantillas.SembrarPlantillaInicialComando(), ct);
    }
}
