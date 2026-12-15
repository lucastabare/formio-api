namespace Formio.Application.Comunes.Interfaces;

public sealed record EjercicioExterno(
    string IdExterno,
    string Nombre,
    IReadOnlyList<string> MusculosPrimarios,
    IReadOnlyList<string> MusculosSecundarios,
    string? Equipamiento,
    string? Nivel,
    string? Categoria,
    string? Mecanica,
    IReadOnlyList<string> Instrucciones,
    IReadOnlyList<string> Imagenes);

public interface IExerciseMediaProvider
{
    string Fuente { get; }

    Task<IReadOnlyList<EjercicioExterno>> ObtenerCatalogoAsync(CancellationToken ct);

    Task<Stream> DescargarImagenAsync(string ruta, CancellationToken ct);
}
