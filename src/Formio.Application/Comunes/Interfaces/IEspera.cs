namespace Formio.Application.Comunes.Interfaces;

/// <summary>Pausas de los procesos largos (respetar el rate limit de la IA). En los tests no espera de verdad.</summary>
public interface IEspera
{
    Task EsperarAsync(TimeSpan duracion, CancellationToken ct);
}
