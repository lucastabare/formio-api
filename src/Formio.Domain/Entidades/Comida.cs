using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

public sealed record DatosItem(Guid? AlimentoId, string Descripcion, decimal Gramos, Nutrientes Nutrientes, OrigenItem Origen);

public sealed class Comida : EntidadDeUsuario
{
    private readonly List<ComidaItem> _items = [];

    private Comida()
    {
    }

    public DateOnly Fecha { get; private set; }

    public TipoComida Tipo { get; private set; }

    public TimeOnly? Hora { get; private set; }

    public string? Nota { get; private set; }

    public decimal KcalTotal { get; private set; }

    public decimal ProteinaG { get; private set; }

    public decimal CarbohidratosG { get; private set; }

    public decimal GrasaG { get; private set; }

    public IReadOnlyList<ComidaItem> Items => _items;

    public static Comida Crear(DateOnly fecha, TipoComida tipo, TimeOnly? hora, string? nota, IEnumerable<DatosItem> items)
    {
        var comida = new Comida
        {
            Fecha = fecha,
            Tipo = tipo,
            Hora = hora,
            Nota = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim()
        };

        foreach (var item in items)
        {
            comida._items.Add(ComidaItem.Crear(comida.Id, item));
        }

        comida.RecalcularTotales();
        comida.Publicar(new ComidaRegistradaEvent(comida.Id, fecha));
        return comida;
    }

    public ComidaItem AgregarItem(DatosItem datos)
    {
        var item = ComidaItem.Crear(Id, datos);
        _items.Add(item);
        RecalcularTotales();
        Publicar(new ComidaRegistradaEvent(Id, Fecha));
        return item;
    }

    public bool QuitarItem(Guid itemId)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return false;
        }

        _items.Remove(item);
        RecalcularTotales();
        Publicar(new ComidaModificadaEvent(Fecha));
        return true;
    }

    public void Eliminar() => Publicar(new ComidaModificadaEvent(Fecha));

    public Nutrientes Totales => new(KcalTotal, ProteinaG, CarbohidratosG, GrasaG);

    private void RecalcularTotales()
    {
        var total = _items.Aggregate(Nutrientes.Cero, (acumulado, i) => acumulado + i.Nutrientes).Redondear();
        KcalTotal = total.Kcal;
        ProteinaG = total.ProteinaG;
        CarbohidratosG = total.CarbohidratosG;
        GrasaG = total.GrasaG;
    }
}

public sealed class ComidaItem : Entidad
{
    private ComidaItem()
    {
    }

    public Guid ComidaId { get; private set; }

    public Guid? AlimentoId { get; private set; }

    public string Descripcion { get; private set; } = string.Empty;

    public decimal Gramos { get; private set; }

    public decimal Kcal { get; private set; }

    public decimal ProteinaG { get; private set; }

    public decimal CarbohidratosG { get; private set; }

    public decimal GrasaG { get; private set; }

    public OrigenItem Origen { get; private set; }

    public Nutrientes Nutrientes => new(Kcal, ProteinaG, CarbohidratosG, GrasaG);

    internal static ComidaItem Crear(Guid comidaId, DatosItem datos)
    {
        var n = datos.Nutrientes.Redondear();
        return new ComidaItem
        {
            ComidaId = comidaId,
            AlimentoId = datos.AlimentoId,
            Descripcion = datos.Descripcion.Trim(),
            Gramos = Math.Round(datos.Gramos, 1),
            Kcal = n.Kcal,
            ProteinaG = n.ProteinaG,
            CarbohidratosG = n.CarbohidratosG,
            GrasaG = n.GrasaG,
            Origen = datos.Origen
        };
    }
}
