using System.Net.Http.Json;
using System.Text.Json;
using Formio.Application.Comunes.Interfaces;

namespace Formio.Infrastructure.Ejercicios;

public sealed class FreeExerciseDbProvider(HttpClient http) : IExerciseMediaProvider
{
    public const string UrlBase = "https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/";
    public const string RutaCatalogo = "dist/exercises.json";
    public const string CarpetaImagenes = "exercises/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Fuente => "free-exercise-db";

    public async Task<IReadOnlyList<EjercicioExterno>> ObtenerCatalogoAsync(CancellationToken ct)
    {
        var filas = await http.GetFromJsonAsync<List<Fila>>(RutaCatalogo, Json, ct) ?? [];
        return filas
            .Where(f => !string.IsNullOrWhiteSpace(f.Id) && !string.IsNullOrWhiteSpace(f.Name))
            .Select(f => new EjercicioExterno(
                f.Id!,
                f.Name!.Trim(),
                f.PrimaryMuscles ?? [],
                f.SecondaryMuscles ?? [],
                f.Equipment,
                f.Level,
                f.Category,
                f.Mechanic,
                f.Instructions ?? [],
                f.Images ?? []))
            .ToList();
    }

    public async Task<Stream> DescargarImagenAsync(string ruta, CancellationToken ct)
    {
        var respuesta = await http.GetAsync(CarpetaImagenes + ruta.TrimStart('/'), HttpCompletionOption.ResponseHeadersRead, ct);
        respuesta.EnsureSuccessStatusCode();
        var memoria = new MemoryStream();
        await respuesta.Content.CopyToAsync(memoria, ct);
        memoria.Position = 0;
        return memoria;
    }

    private sealed record Fila(
        string? Id,
        string? Name,
        string? Level,
        string? Mechanic,
        string? Equipment,
        List<string>? PrimaryMuscles,
        List<string>? SecondaryMuscles,
        List<string>? Instructions,
        string? Category,
        List<string>? Images);
}
