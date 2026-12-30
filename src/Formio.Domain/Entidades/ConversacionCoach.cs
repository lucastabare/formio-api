using Formio.Domain.Comunes;
using Formio.Domain.Enums;

namespace Formio.Domain.Entidades;

public sealed class ConversacionCoach : EntidadDeUsuario
{
    public const int LargoTitulo = 60;

    private readonly List<MensajeCoach> _mensajes = [];

    private ConversacionCoach()
    {
    }

    public string Titulo { get; private set; } = string.Empty;

    public DateTime FechaCreacion { get; private set; }

    public DateTime FechaUltimoMensaje { get; private set; }

    public IReadOnlyList<MensajeCoach> Mensajes => _mensajes;

    public static ConversacionCoach Iniciar(string primerTexto, DateTime ahora)
    {
        var texto = primerTexto.Trim().ReplaceLineEndings(" ");
        return new ConversacionCoach
        {
            Titulo = texto.Length <= LargoTitulo ? texto : texto[..(LargoTitulo - 1)] + "…",
            FechaCreacion = ahora,
            FechaUltimoMensaje = ahora
        };
    }

    public MensajeCoach Agregar(RolMensaje rol, string texto, DateTime ahora, string? recetaJson = null)
    {
        var mensaje = MensajeCoach.Crear(Id, rol, texto, ahora, recetaJson);
        _mensajes.Add(mensaje);
        FechaUltimoMensaje = ahora;
        return mensaje;
    }
}

public sealed class MensajeCoach : Entidad
{
    private MensajeCoach()
    {
    }

    public Guid ConversacionId { get; private set; }

    public RolMensaje Rol { get; private set; }

    public string Texto { get; private set; } = string.Empty;

    public DateTime FechaHora { get; private set; }

    /// <summary>Receta que propuso el coach, tal como la devolvió la IA (JSON). Solo en mensajes del coach.</summary>
    public string? RecetaJson { get; private set; }

    internal static MensajeCoach Crear(Guid conversacionId, RolMensaje rol, string texto, DateTime ahora, string? recetaJson) => new()
    {
        ConversacionId = conversacionId,
        Rol = rol,
        Texto = texto.Trim(),
        FechaHora = ahora,
        RecetaJson = rol == RolMensaje.Coach ? recetaJson : null
    };
}
