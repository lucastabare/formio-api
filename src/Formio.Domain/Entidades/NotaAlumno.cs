using Formio.Domain.Comunes;

namespace Formio.Domain.Entidades;

/// <summary>Nota privada de un profe o admin sobre un alumno. El alumno nunca la ve.</summary>
public sealed class NotaAlumno : Entidad
{
    public const int MaxTexto = 4000;

    private NotaAlumno()
    {
    }

    public Guid AlumnoId { get; private set; }

    public Guid AutorId { get; private set; }

    public string Texto { get; private set; } = string.Empty;

    public DateTime FechaCreacion { get; private set; }

    public DateTime? FechaModificacion { get; private set; }

    public static NotaAlumno Crear(Guid alumnoId, Guid autorId, string texto, DateTime ahora) =>
        new() { AlumnoId = alumnoId, AutorId = autorId, Texto = texto.Trim(), FechaCreacion = ahora };

    public void Editar(string texto, DateTime ahora)
    {
        Texto = texto.Trim();
        FechaModificacion = ahora;
    }
}
