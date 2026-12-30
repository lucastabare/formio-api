using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Seguimiento;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Usuarios;

/// <summary>Arma los <see cref="UsuarioDto"/> de varios usuarios a la vez (profe, creador, último pesaje, plan, adherencia).</summary>
public sealed class ServicioUsuarios(IFormioDbContext db, ResumenAlumnos resumen)
{
    public async Task<IReadOnlyList<UsuarioDto>> MapearAsync(IReadOnlyList<Usuario> usuarios, CancellationToken ct)
    {
        if (usuarios.Count == 0)
        {
            return [];
        }

        var ids = usuarios.Select(u => u.Id).ToList();
        var referidos = usuarios.SelectMany(u => new[] { u.ProfeId, u.CreadoPorId }).OfType<Guid>().Distinct().ToList();
        var personas = await db.Usuarios.AsNoTracking()
            .Where(u => referidos.Contains(u.Id))
            .Select(u => new { u.Id, u.Nombre, u.Apellido })
            .ToDictionaryAsync(u => u.Id, u => new PersonaRefDto(u.Id, u.Nombre, u.Apellido), ct);

        var alumnos = usuarios.Where(u => u.TieneRol(RolUsuario.Alumno)).Select(u => u.Id).ToList();
        var profes = usuarios.Where(u => u.TieneRol(RolUsuario.Profe)).Select(u => u.Id).ToList();
        var pesajes = await resumen.UltimosPesajesAsync(alumnos, ct);
        var planes = await resumen.PlanesAsync(alumnos, ct);
        var adherencias = await resumen.AdherenciaAsync(alumnos, ct);
        var cantidades = profes.Count == 0
            ? []
            : await db.Usuarios.AsNoTracking()
                .Where(u => u.ProfeId != null && profes.Contains(u.ProfeId.Value))
                .GroupBy(u => u.ProfeId!.Value)
                .Select(g => new { ProfeId = g.Key, Cantidad = g.Count() })
                .ToDictionaryAsync(g => g.ProfeId, g => g.Cantidad, ct);

        return usuarios.Select(u => new UsuarioDto(
            u.Id,
            u.Nombre,
            u.Apellido,
            u.Email,
            u.Telefono,
            u.Roles.Select(r => r.Rol).Order().ToList(),
            u.Activo,
            u.DebeCambiarPassword,
            u.FechaCreacion,
            u.FechaUltimoLogin,
            u.ProfeId is { } profe ? personas.GetValueOrDefault(profe) : null,
            u.CreadoPorId is { } creador ? personas.GetValueOrDefault(creador) : null,
            planes.GetValueOrDefault(u.Id),
            pesajes.GetValueOrDefault(u.Id),
            adherencias.GetValueOrDefault(u.Id),
            u.TieneRol(RolUsuario.Profe) ? cantidades.GetValueOrDefault(u.Id) : null)).ToList();
    }

    public async Task<UsuarioDto> MapearAsync(Usuario usuario, CancellationToken ct) => (await MapearAsync([usuario], ct))[0];

    /// <summary>Revoca todas las sesiones del usuario (desactivación o reseteo de contraseña).</summary>
    public async Task RevocarSesionesAsync(Guid usuarioId, DateTime ahoraUtc, CancellationToken ct)
    {
        var activos = await db.RefreshTokens.Where(t => t.UsuarioId == usuarioId && t.FechaRevocacion == null).ToListAsync(ct);
        activos.ForEach(t => t.Revocar(ahoraUtc));
    }
}
