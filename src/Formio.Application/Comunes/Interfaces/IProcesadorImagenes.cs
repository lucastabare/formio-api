namespace Formio.Application.Comunes.Interfaces;

public interface IProcesadorImagenes
{
    /// <summary>
    /// Decodifica jpg, png o webp (por contenido), la achica a 800 px de lado mayor (sin agrandar) y la devuelve en JPEG
    /// calidad 85. Null si no es una imagen de esos formatos.
    /// </summary>
    Task<byte[]?> NormalizarAsync(Stream contenido, CancellationToken ct);
}
