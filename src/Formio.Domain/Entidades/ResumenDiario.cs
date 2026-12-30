namespace Formio.Domain.Entidades;

public sealed class ResumenDiario
{
    private ResumenDiario()
    {
    }

    public Guid UsuarioId { get; private set; }

    public DateOnly Fecha { get; private set; }

    public decimal KcalConsumidas { get; private set; }

    public decimal ProteinaG { get; private set; }

    public decimal CarbohidratosG { get; private set; }

    public decimal GrasaG { get; private set; }

    public int CantidadComidas { get; private set; }

    public int? KcalObjetivo { get; private set; }

    public int? ProteinaObjetivoG { get; private set; }

    public decimal KcalQuemadasCinta { get; private set; }

    public decimal KcalQuemadasGym { get; private set; }

    public decimal KcalQuemadas => KcalQuemadasCinta + KcalQuemadasGym;

    public DateTime FechaCalculo { get; private set; }

    public static ResumenDiario Crear(Guid usuarioId, DateOnly fecha) => new() { UsuarioId = usuarioId, Fecha = fecha };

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

    public void ActualizarActividad(decimal kcalCinta, decimal kcalGym, DateTime ahora)
    {
        KcalQuemadasCinta = Math.Round(kcalCinta, 2);
        KcalQuemadasGym = Math.Round(kcalGym, 2);
        FechaCalculo = ahora;
    }
}
