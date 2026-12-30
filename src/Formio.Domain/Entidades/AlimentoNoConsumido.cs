using Formio.Domain.Comunes;

namespace Formio.Domain.Entidades;

public sealed class AlimentoNoConsumido : EntidadDeUsuario
{
    private AlimentoNoConsumido()
    {
    }

    public string Nombre { get; private set; } = string.Empty;

    public string? ExcepcionesTexto { get; private set; }

    public int Orden { get; private set; }

    public IReadOnlyList<string> Excepciones =>
        string.IsNullOrWhiteSpace(ExcepcionesTexto)
            ? []
            : ExcepcionesTexto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static AlimentoNoConsumido Crear(string nombre, IEnumerable<string>? excepciones, int orden)
    {
        var lista = (excepciones ?? []).Select(e => e.Trim()).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new AlimentoNoConsumido
        {
            Nombre = nombre.Trim(),
            ExcepcionesTexto = lista.Count == 0 ? null : string.Join(',', lista),
            Orden = orden
        };
    }
}
