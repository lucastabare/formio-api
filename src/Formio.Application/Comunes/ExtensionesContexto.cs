using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Comunes;

public static class ExtensionesContexto
{
    public static Task<Perfil?> PerfilAsync(this IFormioDbContext db, CancellationToken ct) =>
        db.Perfiles.OrderBy(p => p.Id).FirstOrDefaultAsync(ct);

    public static Task<PlanEntrenamiento?> PlanActivoAsync(this IFormioDbContext db, CancellationToken ct) =>
        db.PlanesEntrenamiento
            .Include(p => p.Rutinas).ThenInclude(r => r.Ejercicios)
            .Where(p => p.Activo)
            .OrderByDescending(p => p.FechaCreacion)
            .FirstOrDefaultAsync(ct);
}
