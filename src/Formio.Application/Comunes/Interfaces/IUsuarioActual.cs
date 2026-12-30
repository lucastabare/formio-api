using Formio.Domain.Enums;

namespace Formio.Application.Comunes.Interfaces;

/// <summary>
/// Usuario en nombre de quien corre el request (scoped). En HTTP lo fija el middleware de estado de usuario a partir
/// del JWT y de la base; un job lo fija a mano en el scope de cada usuario. Los handlers filtran por <see cref="Id"/>.
/// </summary>
public interface IUsuarioActual
{
    bool Autenticado { get; }

    /// <summary>Id del usuario. Falla si no hay usuario en el scope (un handler de usuario corriendo sin contexto es un bug).</summary>
    Guid Id { get; }

    IReadOnlyCollection<RolUsuario> Roles { get; }

    bool EsAdmin => Roles.Contains(RolUsuario.Admin);

    bool EsProfe => Roles.Contains(RolUsuario.Profe);

    bool EsAlumno => Roles.Contains(RolUsuario.Alumno);
}
