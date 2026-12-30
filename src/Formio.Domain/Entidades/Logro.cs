using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

public sealed class Logro : EntidadDeUsuario
{
    private Logro()
    {
    }

    public TipoLogro Tipo { get; private set; }

    public string Titulo { get; private set; } = string.Empty;

    public string Descripcion { get; private set; } = string.Empty;

    public decimal Valor { get; private set; }

    public DateTime Fecha { get; private set; }

    public static Logro Crear(TipoLogro tipo, string titulo, string descripcion, decimal valor, DateTime fecha)
    {
        var logro = new Logro { Tipo = tipo, Titulo = titulo, Descripcion = descripcion, Valor = valor, Fecha = fecha };
        logro.Publicar(new LogroObtenidoEvent(logro.Id));
        return logro;
    }
}
