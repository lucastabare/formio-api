using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Comunes;

public static class ExtensionesContexto
{
    public static Task<Perfil?> PerfilAsync(this IFormioDbContext db, Guid usuarioId, CancellationToken ct) =>
        db.Perfiles.FirstOrDefaultAsync(p => p.UsuarioId == usuarioId, ct);

    public static async Task<IReadOnlyList<RolUsuario>> UsuarioRoles(this IFormioDbContext db, Guid usuarioId, CancellationToken ct) =>
        await db.Usuarios.AsNoTracking().Where(u => u.Id == usuarioId).SelectMany(u => u.Roles.Select(r => r.Rol)).ToListAsync(ct);

    /// <summary>El dueño: el usuario más antiguo (el de la versión de un solo usuario).</summary>
    public static Task<Guid?> PropietarioIdAsync(this IFormioDbContext db, CancellationToken ct) =>
        db.Usuarios.AsNoTracking().OrderBy(u => u.FechaCreacion).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);

    public static Task<PlanEntrenamiento?> PlanActivoAsync(this IFormioDbContext db, Guid usuarioId, CancellationToken ct) =>
        db.PlanesEntrenamiento
            .Include(p => p.Rutinas).ThenInclude(r => r.Ejercicios)
            .Where(p => p.UsuarioId == usuarioId && p.Activo)
            .OrderByDescending(p => p.FechaCreacion)
            .FirstOrDefaultAsync(ct);
}
