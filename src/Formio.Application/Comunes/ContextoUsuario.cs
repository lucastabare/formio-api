using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Enums;

namespace Formio.Application.Comunes;

public sealed class ContextoUsuario : IUsuarioActual
{
    private Guid? _id;
    private IReadOnlyCollection<RolUsuario> _roles = [];

    public bool Autenticado => _id is not null;

    public Guid Id => _id ?? throw new InvalidOperationException("No hay un usuario actual en este scope.");

    public IReadOnlyCollection<RolUsuario> Roles => _roles;

    public void Establecer(Guid id, IEnumerable<RolUsuario> roles)
    {
        _id = id;
        _roles = roles.Distinct().ToList();
    }
}
