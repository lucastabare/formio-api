using System.Collections.Concurrent;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Comunes;

public sealed record EstadoUsuario(Guid Id, bool Activo, bool DebeCambiarPassword, IReadOnlyList<RolUsuario> Roles);

/// <summary>
/// Estado vigente de cada usuario (activo, contraseña temporal, roles) para el middleware de cada request. Se lee de la
/// base con una caché de 30 s que se invalida al cambiar el usuario: una desactivación o un rol nuevo aplican sin
/// esperar a que venza el access token.
/// </summary>
public sealed class CacheEstadoUsuarios(IReloj reloj)
{
    public static readonly TimeSpan Duracion = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Guid, (EstadoUsuario? Estado, DateTime Vence)> _cache = new();

    public async Task<EstadoUsuario?> ObtenerAsync(Guid id, IFormioDbContext db, CancellationToken ct)
    {
        var ahora = reloj.UtcAhora;
        if (_cache.TryGetValue(id, out var guardado) && guardado.Vence > ahora)
        {
            return guardado.Estado;
        }

        var usuario = await db.Usuarios.AsNoTracking().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id, ct);
        var estado = usuario is null
            ? null
            : new EstadoUsuario(usuario.Id, usuario.Activo, usuario.DebeCambiarPassword, usuario.Roles.Select(r => r.Rol).ToList());
        _cache[id] = (estado, ahora.Add(Duracion));
        return estado;
    }

    public void Invalidar(Guid id) => _cache.TryRemove(id, out _);
}
