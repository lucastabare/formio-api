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

public sealed class RecalcularProgresoObjetivoHandler(IFormioDbContext db, ServicioPesosPerfil pesos, IUsuarioActual usuario)
    : INotificationHandler<PesoRegistradoEvent>, INotificationHandler<PesoModificadoEvent>, INotificationHandler<PesoEliminadoEvent>
{
    public Task Handle(PesoRegistradoEvent notification, CancellationToken cancellationToken) => RecalcularAsync(cancellationToken);

    public Task Handle(PesoModificadoEvent notification, CancellationToken cancellationToken) => RecalcularAsync(cancellationToken);

    public Task Handle(PesoEliminadoEvent notification, CancellationToken cancellationToken) => RecalcularAsync(cancellationToken);

    private async Task RecalcularAsync(CancellationToken ct)
    {
        var perfil = await db.PerfilAsync(usuario.Id, ct);
        if (perfil is null)
        {
            return;
        }

        await pesos.ActualizarAsync(perfil, ct);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class GenerarLogrosDePesoHandler(IFormioDbContext db, IReloj reloj, IUsuarioActual usuario)
    : INotificationHandler<PesoRegistradoEvent>
{
    public async Task Handle(PesoRegistradoEvent notification, CancellationToken cancellationToken)
    {
        // Inicial: el manual del perfil si está; si no, el primer pesaje (y con un solo pesaje no hay nada que festejar).
        var manual = (await db.PerfilAsync(usuario.Id, cancellationToken))?.PesoInicialManualKg;
        var pesajes = db.Pesajes.AsNoTracking().Where(p => p.UsuarioId == usuario.Id);
        var anteriores = pesajes.Where(p => p.Id != notification.PesajeId);
        var hayAnteriores = await anteriores.AnyAsync(cancellationToken);
        if (!hayAnteriores && manual is null)
        {
            return;
        }

        var inicial = manual
            ?? await pesajes.OrderBy(p => p.FechaHora).Select(p => p.PesoKg).FirstAsync(cancellationToken);
        var minimoAnterior = hayAnteriores ? await anteriores.MinAsync(p => (decimal?)p.PesoKg, cancellationToken) : null;
        var mayorKg = await db.Logros.AsNoTracking()
            .Where(l => l.UsuarioId == usuario.Id && l.Tipo == TipoLogro.KgBajado)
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
