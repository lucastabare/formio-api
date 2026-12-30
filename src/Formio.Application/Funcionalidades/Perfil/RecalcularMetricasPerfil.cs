using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Perfil;

/// <summary>Peso inicial efectivo, progreso y métricas: el perfil cambió o cambió su peso de partida.</summary>
public sealed class RecalcularMetricasPerfilHandler(IFormioDbContext db, ServicioPesosPerfil pesos)
    : INotificationHandler<PerfilActualizadoEvent>
{
    public async Task Handle(PerfilActualizadoEvent notification, CancellationToken cancellationToken)
    {
        var perfil = await db.Perfiles.FirstOrDefaultAsync(p => p.Id == notification.PerfilId, cancellationToken);
        if (perfil is null)
        {
            return;
        }

        await pesos.ActualizarAsync(perfil, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Vuelca en el perfil el peso actual, el primer pesaje (o el inicial manual) y el mínimo, y recalcula.</summary>
public sealed class ServicioPesosPerfil(IFormioDbContext db, IReloj reloj)
{
    public async Task ActualizarAsync(Domain.Entidades.Perfil perfil, CancellationToken ct)
    {
        var pesajes = db.Pesajes.AsNoTracking().Where(p => p.UsuarioId == perfil.UsuarioId);
        var actual = await pesajes.OrderByDescending(p => p.FechaHora).Select(p => (decimal?)p.PesoKg).FirstOrDefaultAsync(ct);
        var primero = await pesajes.OrderBy(p => p.FechaHora).Select(p => new { p.PesoKg, p.Fecha }).FirstOrDefaultAsync(ct);
        var minimo = await pesajes.MinAsync(p => (decimal?)p.PesoKg, ct);

        perfil.ActualizarPesos(actual, primero?.PesoKg, minimo, reloj.Ahora, primero?.Fecha);
        await ObjetivosDelDia.ActualizarAsync(db, perfil, reloj, ct);
    }
}

internal static class ObjetivosDelDia
{
    public static async Task ActualizarAsync(IFormioDbContext db, Domain.Entidades.Perfil perfil, IReloj reloj, CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var resumen = await db.ResumenesDiarios.FirstOrDefaultAsync(r => r.UsuarioId == perfil.UsuarioId && r.Fecha == hoy, ct);
        resumen?.Actualizar(
            new Domain.Entidades.Nutrientes(resumen.KcalConsumidas, resumen.ProteinaG, resumen.CarbohidratosG, resumen.GrasaG),
            resumen.CantidadComidas,
            perfil.KcalObjetivo,
            perfil.ProteinaObjetivoG,
            reloj.Ahora);
    }
}
