using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Perfil;

public sealed class RecalcularMetricasPerfilHandler(IFormioDbContext db, IReloj reloj)
    : INotificationHandler<PerfilActualizadoEvent>
{
    public async Task Handle(PerfilActualizadoEvent notification, CancellationToken cancellationToken)
    {
        var perfil = await db.Perfiles.FirstOrDefaultAsync(p => p.Id == notification.PerfilId, cancellationToken);
        if (perfil is null)
        {
            return;
        }

        perfil.Recalcular(reloj.Ahora);
        await ObjetivosDelDia.ActualizarAsync(db, perfil, reloj, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

internal static class ObjetivosDelDia
{
    public static async Task ActualizarAsync(IFormioDbContext db, Domain.Entidades.Perfil perfil, IReloj reloj, CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var resumen = await db.ResumenesDiarios.FirstOrDefaultAsync(r => r.Fecha == hoy, ct);
        resumen?.Actualizar(
            new Domain.Entidades.Nutrientes(resumen.KcalConsumidas, resumen.ProteinaG, resumen.CarbohidratosG, resumen.GrasaG),
            resumen.CantidadComidas,
            perfil.KcalObjetivo,
            perfil.ProteinaObjetivoG,
            reloj.Ahora);
    }
}
