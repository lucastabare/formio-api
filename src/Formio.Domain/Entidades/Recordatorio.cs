using Formio.Domain.Comunes;
using Formio.Domain.Enums;

namespace Formio.Domain.Entidades;

public sealed class Recordatorio : EntidadDeUsuario
{
    private Recordatorio()
    {
    }

    public DateOnly Fecha { get; private set; }

    public TipoRecordatorio Tipo { get; private set; }

    public DateTime FechaHoraProgramada { get; private set; }

    public EstadoRecordatorio Estado { get; private set; }

    public DateTime? FechaCumplido { get; private set; }

    public DateTime? FechaNotificado { get; private set; }

    public Guid? NotificacionId { get; private set; }

    public bool Entregado { get; private set; }

    public DateTime? FechaEntregado { get; private set; }

    public static Recordatorio Crear(DateOnly fecha, TipoRecordatorio tipo, TimeOnly hora) => new()
    {
        Fecha = fecha,
        Tipo = tipo,
        FechaHoraProgramada = fecha.ToDateTime(hora),
        Estado = EstadoRecordatorio.Pendiente
    };

    public void Reprogramar(TimeOnly hora)
    {
        if (Estado == EstadoRecordatorio.Pendiente)
        {
            FechaHoraProgramada = Fecha.ToDateTime(hora);
        }
    }

    public void MarcarCumplido(DateTime ahora)
    {
        if (Estado == EstadoRecordatorio.Cumplido)
        {
            return;
        }

        Estado = EstadoRecordatorio.Cumplido;
        FechaCumplido = ahora;
    }

    public bool MarcarNotificado(Guid notificacionId, DateTime ahora)
    {
        if (Estado != EstadoRecordatorio.Pendiente)
        {
            return false;
        }

        Estado = EstadoRecordatorio.Notificado;
        NotificacionId = notificacionId;
        FechaNotificado = ahora;
        return true;
    }

    public void MarcarEntregado(DateTime ahora)
    {
        Entregado = true;
        FechaEntregado ??= ahora;
    }
}
