using Formio.Domain.Comunes;

namespace Formio.Domain.Entidades;

public sealed record Nutrientes(decimal Kcal, decimal ProteinaG, decimal CarbohidratosG, decimal GrasaG)
{
    public static readonly Nutrientes Cero = new(0, 0, 0, 0);

    public static Nutrientes operator +(Nutrientes a, Nutrientes b) =>
        new(a.Kcal + b.Kcal, a.ProteinaG + b.ProteinaG, a.CarbohidratosG + b.CarbohidratosG, a.GrasaG + b.GrasaG);

    public Nutrientes Redondear() =>
        new(Math.Round(Kcal, 0), Math.Round(ProteinaG, 1), Math.Round(CarbohidratosG, 1), Math.Round(GrasaG, 1));
}

public sealed record DatosAlimento(
    string Nombre,
    string Categoria,
    decimal KcalPor100g,
    decimal ProteinaPor100g,
    decimal CarbohidratosPor100g,
    decimal GrasaPor100g,
    decimal? FibraPor100g,
    decimal? GramosPorUnidad,
    string? NombreUnidad);

public sealed class Alimento : Entidad
{
    private Alimento()
    {
    }

    public string Nombre { get; private set; } = string.Empty;

    public string Categoria { get; private set; } = string.Empty;

    public decimal KcalPor100g { get; private set; }

    public decimal ProteinaPor100g { get; private set; }

    public decimal CarbohidratosPor100g { get; private set; }

    public decimal GrasaPor100g { get; private set; }

    public decimal? FibraPor100g { get; private set; }

    public decimal? GramosPorUnidad { get; private set; }

    public string? NombreUnidad { get; private set; }

    public bool EsPersonalizado { get; private set; }

    /// <summary>Usuario que cargó el alimento personalizado (el catálogo es compartido).</summary>
    public Guid? CreadoPorId { get; private set; }

    public static Alimento Crear(DatosAlimento datos, bool esPersonalizado, Guid? creadoPorId = null) => new()
    {
        Nombre = datos.Nombre.Trim(),
        Categoria = datos.Categoria.Trim(),
        KcalPor100g = datos.KcalPor100g,
        ProteinaPor100g = datos.ProteinaPor100g,
        CarbohidratosPor100g = datos.CarbohidratosPor100g,
        GrasaPor100g = datos.GrasaPor100g,
        FibraPor100g = datos.FibraPor100g,
        GramosPorUnidad = datos.GramosPorUnidad,
        NombreUnidad = string.IsNullOrWhiteSpace(datos.NombreUnidad) ? null : datos.NombreUnidad.Trim(),
        EsPersonalizado = esPersonalizado,
        CreadoPorId = creadoPorId
    };

    public Nutrientes Para(decimal gramos) => new Nutrientes(
        KcalPor100g * gramos / 100m,
        ProteinaPor100g * gramos / 100m,
        CarbohidratosPor100g * gramos / 100m,
        GrasaPor100g * gramos / 100m).Redondear();
}
