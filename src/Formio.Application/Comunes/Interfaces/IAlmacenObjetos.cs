namespace Formio.Application.Comunes.Interfaces;

public interface IAlmacenObjetos
{
    bool EstaConfigurado { get; }

    Task PrepararBucketPublicoAsync(CancellationToken ct);

    Task SubirAsync(string clave, Stream contenido, string contentType, CancellationToken ct);

    Task<bool> ExisteAsync(string clave, CancellationToken ct);

    string? UrlPublica(string? clave);
}
