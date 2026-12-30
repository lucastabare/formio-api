using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

/// <summary>Caminata en la cinta de casa (durante las dailys).</summary>
public sealed class SesionCinta : EntidadDeUsuario
{
    private SesionCinta()
    {
    }

    public DateOnly Fecha { get; private set; }

    public DateTime FechaHoraInicio { get; private set; }

    public int Minutos { get; private set; }

    public decimal VelocidadKmh { get; private set; }

    public decimal InclinacionPct { get; private set; }

    public decimal PesoKgUsado { get; private set; }

    public decimal KcalEstimadas { get; private set; }

    public string? Nota { get; private set; }

    public DateTime FechaCreacion { get; private set; }

    public static SesionCinta Registrar(
        DateTime fechaHoraInicio, int minutos, decimal velocidadKmh, decimal inclinacionPct, decimal pesoKg, string? nota, DateTime utcAhora)
    {
        var sesion = new SesionCinta
        {
            FechaHoraInicio = fechaHoraInicio,
            Fecha = DateOnly.FromDateTime(fechaHoraInicio),
            Minutos = minutos,
            VelocidadKmh = Math.Round(velocidadKmh, 1),
            InclinacionPct = Math.Round(inclinacionPct, 1),
            PesoKgUsado = Math.Round(pesoKg, 2),
            Nota = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim(),
            FechaCreacion = utcAhora
        };
        sesion.KcalEstimadas = CalculadoraGasto.KcalCaminata(minutos, sesion.VelocidadKmh, sesion.InclinacionPct, sesion.PesoKgUsado);
        sesion.Publicar(new CintaRegistradaEvent(sesion.Id, sesion.Fecha, sesion.KcalEstimadas));
        return sesion;
    }
}
