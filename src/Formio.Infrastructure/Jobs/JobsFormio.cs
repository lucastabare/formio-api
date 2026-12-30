using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Enums;
using Hangfire;
using Hangfire.Server;
using MediatR;

namespace Formio.Infrastructure.Jobs;

public sealed class JobsFormio(ISender mediador)
{
    [AutomaticRetry(Attempts = 2)]
    public Task GenerarRecordatoriosDelDiaAsync() => mediador.Send(new GenerarRecordatoriosDelDiaComando());

    [AutomaticRetry(Attempts = 2)]
    public Task VerificarRecordatorioAsync(TipoRecordatorio tipo) => mediador.Send(new VerificarRecordatorioComando(tipo));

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
    }
}
