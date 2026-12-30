using Formio.Domain.Comunes;
using Formio.Domain.Enums;

namespace Formio.Domain.Entidades;

public sealed class Racha : EntidadDeUsuario
{
    private Racha()
    {
    }

    public TipoRacha Tipo { get; private set; }

    public int Actual { get; private set; }

    public int Mejor { get; private set; }

    public DateOnly? UltimaFecha { get; private set; }

    public DateTime FechaCalculo { get; private set; }

    public static Racha Crear(TipoRacha tipo) => new() { Tipo = tipo };

    public void Actualizar(int actual, DateOnly? ultimaFecha, DateTime ahora)
    {
        Actual = actual;
        Mejor = Math.Max(Mejor, actual);
        UltimaFecha = ultimaFecha;
        FechaCalculo = ahora;
    }
}
