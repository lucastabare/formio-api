using Formio.Application.Comunes.Interfaces;

namespace Formio.Infrastructure.Jobs;

public sealed class Espera(TimeProvider tiempo) : IEspera
{
    public Task EsperarAsync(TimeSpan duracion, CancellationToken ct) =>
        duracion <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(duracion, tiempo, ct);
}
