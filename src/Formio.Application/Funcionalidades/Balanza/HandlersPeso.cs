using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Calculos;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Balanza;

public sealed class MarcarRecordatorioPesoCumplidoHandler(ServicioRecordatorios recordatorios)
    : INotificationHandler<PesoRegistradoEvent>, INotificationHandler<PesoModificadoEvent>
{
    public Task Handle(PesoRegistradoEvent notification, CancellationToken cancellationToken) =>
        recordatorios.CumplirAsync(notification.Fecha, TipoRecordatorio.Peso, cancellationToken);

    /// <summary>Si la edición mueve el pesaje a otro día, ese día queda con peso cargado.</summary>
    public Task Handle(PesoModificadoEvent notification, CancellationToken cancellationToken) =>
        notification.Fecha == notification.FechaAnterior
            ? Task.CompletedTask
            : recordatorios.CumplirAsync(notification.Fecha, TipoRecordatorio.Peso, cancellationToken);
}

public sealed class RecalcularProgresoObjetivoHandler(IFormioDbContext db, IReloj reloj)
    : INotificationHandler<PesoRegistradoEvent>, INotificationHandler<PesoModificadoEvent>, INotificationHandler<PesoEliminadoEvent>
{
    public Task Handle(PesoRegistradoEvent notification, CancellationToken cancellationToken) => RecalcularAsync(cancellationToken);

    public Task Handle(PesoModificadoEvent notification, CancellationToken cancellationToken) => RecalcularAsync(cancellationToken);

    public Task Handle(PesoEliminadoEvent notification, CancellationToken cancellationToken) => RecalcularAsync(cancellationToken);

    private async Task RecalcularAsync(CancellationToken ct)
    {
        var perfil = await db.PerfilAsync(ct);
        if (perfil is null)
        {
            return;
        }

        var pesajes = db.Pesajes.AsNoTracking();
        var actual = await pesajes.OrderByDescending(p => p.FechaHora).Select(p => (decimal?)p.PesoKg).FirstOrDefaultAsync(ct);
        var inicial = await pesajes.OrderBy(p => p.FechaHora).Select(p => (decimal?)p.PesoKg).FirstOrDefaultAsync(ct);
        var minimo = await pesajes.MinAsync(p => (decimal?)p.PesoKg, ct);

        perfil.ActualizarPesos(actual, inicial, minimo, reloj.Ahora);
        await ObjetivosDelDia.ActualizarAsync(db, perfil, reloj, ct);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class GenerarLogrosDePesoHandler(IFormioDbContext db, IReloj reloj)
    : INotificationHandler<PesoRegistradoEvent>
{
    public async Task Handle(PesoRegistradoEvent notification, CancellationToken cancellationToken)
    {
        var anteriores = db.Pesajes.AsNoTracking().Where(p => p.Id != notification.PesajeId);
        if (!await anteriores.AnyAsync(cancellationToken))
        {
            return;
        }

        var inicial = await db.Pesajes.AsNoTracking().OrderBy(p => p.FechaHora).Select(p => p.PesoKg).FirstAsync(cancellationToken);
        var minimoAnterior = await anteriores.MinAsync(p => (decimal?)p.PesoKg, cancellationToken);
        var mayorKg = await db.Logros.AsNoTracking()
            .Where(l => l.Tipo == TipoLogro.KgBajado)
            .MaxAsync(l => (decimal?)l.Valor, cancellationToken) ?? 0m;

        var nuevos = CalculadoraLogros.Evaluar(inicial, minimoAnterior, notification.PesoKg, (int)mayorKg);
        if (nuevos.Count == 0)
        {
            return;
        }

        foreach (var logro in nuevos)
        {
            db.Logros.Add(Logro.Crear(logro.Tipo, logro.Titulo, logro.Descripcion, logro.Valor, reloj.Ahora));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
