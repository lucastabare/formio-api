using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Enums;
using Hangfire;
using MediatR;

namespace Formio.Infrastructure.Jobs;

public sealed class JobsFormio(ISender mediador)
{
    [AutomaticRetry(Attempts = 2)]
    public Task GenerarRecordatoriosDelDiaAsync() => mediador.Send(new GenerarRecordatoriosDelDiaComando());

    [AutomaticRetry(Attempts = 2)]
    public Task VerificarRecordatorioAsync(TipoRecordatorio tipo) => mediador.Send(new VerificarRecordatorioComando(tipo));

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(3600)]
    public async Task ImportarEjerciciosAsync()
    {
        var resultado = await mediador.Send(new ImportarEjerciciosComando());
        if (resultado.EsFallido)
        {
            throw new InvalidOperationException(resultado.Error.Mensaje);
        }
    }
}
