namespace Formio.Domain.Comunes;

/// <summary>
/// Agregado con datos de un usuario. Si se guarda sin dueño, el contexto le asigna el usuario actual
/// (ver FormioDbContext); las lecturas filtran explícitamente por <see cref="UsuarioId"/> en cada handler.
/// </summary>
public abstract class EntidadDeUsuario : Entidad
{
    public Guid UsuarioId { get; private set; }

    public void AsignarUsuario(Guid usuarioId)
    {
        if (usuarioId == Guid.Empty)
        {
            throw new ArgumentException("El usuario no puede ser vacío.", nameof(usuarioId));
        }

        if (UsuarioId != Guid.Empty && UsuarioId != usuarioId)
        {
            throw new InvalidOperationException("La entidad ya pertenece a otro usuario.");
        }

        UsuarioId = usuarioId;
    }
}
