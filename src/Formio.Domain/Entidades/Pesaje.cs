using Formio.Domain.Comunes;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

public sealed class Pesaje : EntidadDeUsuario
{
    private Pesaje()
    {
    }

    public DateTime FechaHora { get; private set; }

    public DateOnly Fecha { get; private set; }

    public decimal PesoKg { get; private set; }

    public string? Nota { get; private set; }

    public static Pesaje Registrar(DateTime fechaHora, decimal pesoKg, string? nota)
    {
        var pesaje = new Pesaje
        {
            FechaHora = fechaHora,
            Fecha = DateOnly.FromDateTime(fechaHora),
            PesoKg = Math.Round(pesoKg, 2),
            Nota = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim()
        };
        pesaje.Publicar(new PesoRegistradoEvent(pesaje.Id, pesaje.Fecha, pesaje.PesoKg));
        return pesaje;
    }

    public void Modificar(DateTime fechaHora, decimal pesoKg, string? nota)
    {
        var fechaAnterior = Fecha;
        FechaHora = fechaHora;
        Fecha = DateOnly.FromDateTime(fechaHora);
        PesoKg = Math.Round(pesoKg, 2);
        Nota = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        Publicar(new PesoModificadoEvent(Id, fechaAnterior, Fecha, PesoKg));
    }

    public void Eliminar() => Publicar(new PesoEliminadoEvent(Fecha));
}
