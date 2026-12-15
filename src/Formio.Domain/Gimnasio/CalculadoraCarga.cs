namespace Formio.Domain.Gimnasio;

public sealed record SerieAnterior(decimal? PesoKg, int? Reps);

public static class CalculadoraCarga
{
    public const int SeriesMinimasParaSubir = 2;

    public static decimal? Sugerir(Prescripcion prescripcion, IReadOnlyList<SerieAnterior> ultimaSesion, decimal incrementoKg)
    {
        var conPeso = ultimaSesion.Where(s => s.PesoKg is > 0).ToList();
        if (conPeso.Count == 0)
        {
            return null;
        }

        var peso = conPeso.Max(s => s.PesoKg!.Value);
        var deTrabajo = conPeso.Where(s => s.PesoKg == peso).ToList();

        var completoTodo = prescripcion.PermiteSubirCarga
            && prescripcion.RepsMax is not null
            && incrementoKg > 0
            && deTrabajo.Count >= SeriesMinimasParaSubir
            && deTrabajo.All(s => s.Reps >= prescripcion.RepsMax);

        return completoTodo ? peso + incrementoKg : peso;
    }
}
