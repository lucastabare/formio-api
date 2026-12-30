using Formio.Domain.Comunes;
using Formio.Domain.Enums;

namespace Formio.Domain.Entidades;

public sealed class Notificacion : EntidadDeUsuario
{
    private Notificacion()
    {
    }

    public TipoNotificacion Tipo { get; private set; }

    public string Titulo { get; private set; } = string.Empty;

    public string Mensaje { get; private set; } = string.Empty;

    public DateTime FechaHora { get; private set; }

    public bool Leida { get; private set; }

    public DateTime? FechaLectura { get; private set; }

    public Guid? RecordatorioId { get; private set; }

    public static Notificacion Crear(TipoNotificacion tipo, string titulo, string mensaje, DateTime ahora, Guid? recordatorioId = null) => new()
    {
        Tipo = tipo,
        Titulo = titulo,
        Mensaje = mensaje,
        FechaHora = ahora,
        RecordatorioId = recordatorioId
    };

    public void MarcarLeida(DateTime ahora)
    {
        if (Leida)
        {
            return;
        }

        Leida = true;
        FechaLectura = ahora;
    }
}
