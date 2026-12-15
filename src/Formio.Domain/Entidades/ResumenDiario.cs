namespace Formio.Domain.Entidades;

public sealed class ResumenDiario
{
    private ResumenDiario()
    {
    }

    public DateOnly Fecha { get; private set; }

    public decimal KcalConsumidas { get; private set; }

    public decimal ProteinaG { get; private set; }

    public decimal CarbohidratosG { get; private set; }

    public decimal GrasaG { get; private set; }

    public int CantidadComidas { get; private set; }

    public int? KcalObjetivo { get; private set; }

    public int? ProteinaObjetivoG { get; private set; }

    public DateTime FechaCalculo { get; private set; }

    public static ResumenDiario Crear(DateOnly fecha) => new() { Fecha = fecha };

    public void Actualizar(Nutrientes consumido, int cantidadComidas, int? kcalObjetivo, int? proteinaObjetivoG, DateTime ahora)
    {
        var n = consumido.Redondear();
        KcalConsumidas = n.Kcal;
        ProteinaG = n.ProteinaG;
        CarbohidratosG = n.CarbohidratosG;
        GrasaG = n.GrasaG;
        CantidadComidas = cantidadComidas;
        KcalObjetivo = kcalObjetivo;
        ProteinaObjetivoG = proteinaObjetivoG;
        FechaCalculo = ahora;
    }
}
