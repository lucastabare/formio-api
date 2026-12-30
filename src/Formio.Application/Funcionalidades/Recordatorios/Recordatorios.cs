using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Recordatorios;

public sealed record RecordatorioPendienteDto(Guid Id, TipoRecordatorio Tipo, string Titulo, string Mensaje, DateTime FechaHoraProgramada);

public sealed record ObtenerRecordatoriosPendientesConsulta : IRequest<Result<IReadOnlyList<RecordatorioPendienteDto>>>;

public sealed class RecordatorioPendienteFila
{
    public Guid Id { get; init; }
    public TipoRecordatorio Tipo { get; init; }
    public string Titulo { get; init; } = string.Empty;
    public string Mensaje { get; init; } = string.Empty;
    public DateTime FechaHoraProgramada { get; init; }
}

public sealed class ObtenerRecordatoriosPendientesHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ObtenerRecordatoriosPendientesConsulta, Result<IReadOnlyList<RecordatorioPendienteDto>>>
{
    private const string Sql = """
        SELECT r.`Id`, r.`Tipo`, n.`Titulo`, n.`Mensaje`, r.`FechaHoraProgramada`
        FROM `Recordatorios` r
        INNER JOIN `Notificaciones` n ON n.`Id` = r.`NotificacionId`
        WHERE r.`UsuarioId` = @UsuarioId AND r.`Fecha` = @Hoy AND r.`Estado` = @Notificado AND r.`Entregado` = 0
        ORDER BY r.`FechaHoraProgramada`
        """;

    public async Task<Result<IReadOnlyList<RecordatorioPendienteDto>>> Handle(
        ObtenerRecordatoriosPendientesConsulta request, CancellationToken cancellationToken)
    {
        var filas = await lectura.ListarAsync<RecordatorioPendienteFila>(
            Sql, new { UsuarioId = usuario.Id, Hoy = reloj.Hoy, Notificado = (int)EstadoRecordatorio.Notificado }, cancellationToken);
        return Result.Exito<IReadOnlyList<RecordatorioPendienteDto>>(
            filas.Select(f => new RecordatorioPendienteDto(f.Id, f.Tipo, f.Titulo, f.Mensaje, f.FechaHoraProgramada)).ToList());
    }
}

public sealed record MarcarRecordatorioEntregadoComando(Guid Id) : IRequest<Result>;

public sealed class MarcarRecordatorioEntregadoHandler(IFormioDbContext db, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<MarcarRecordatorioEntregadoComando, Result>
{
    public async Task<Result> Handle(MarcarRecordatorioEntregadoComando request, CancellationToken cancellationToken)
    {
        var recordatorio = await db.Recordatorios.FirstOrDefaultAsync(r => r.Id == request.Id && r.UsuarioId == usuario.Id, cancellationToken);
        if (recordatorio is null)
        {
            return Error.NoEncontrado(CodigosError.RecordatorioNoEncontrado, "No existe ese recordatorio.");
        }

        recordatorio.MarcarEntregado(reloj.Ahora);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Exito();
    }
}

public sealed record GenerarRecordatoriosDelDiaComando : IRequest<Result>;

public sealed class GenerarRecordatoriosDelDiaHandler(ServicioRecordatorios recordatorios, ServicioRacha racha, IReloj reloj)
    : IRequestHandler<GenerarRecordatoriosDelDiaComando, Result>
{
    public async Task<Result> Handle(GenerarRecordatoriosDelDiaComando request, CancellationToken cancellationToken)
    {
        await recordatorios.GenerarDelDiaAsync(reloj.Hoy, cancellationToken);
        await racha.RecalcularAsync(cancellationToken);
        await racha.RecalcularActividadAsync(cancellationToken);
        return Result.Exito();
    }
}

public sealed record VerificarRecordatorioComando(TipoRecordatorio Tipo) : IRequest<Result<bool>>;

public sealed class VerificarRecordatorioHandler(ServicioRecordatorios recordatorios)
    : IRequestHandler<VerificarRecordatorioComando, Result<bool>>
{
    public async Task<Result<bool>> Handle(VerificarRecordatorioComando request, CancellationToken cancellationToken) =>
        await recordatorios.VerificarAsync(request.Tipo, cancellationToken);
}

/// <summary>
/// Paso del job de recordatorios (cada 5 min) para el usuario actual: crea los del día si faltan (y entonces recalcula
/// las rachas, una vez por día) y verifica los pendientes cuya hora ya pasó. Idempotente.
/// </summary>
public sealed record ProcesarRecordatoriosUsuarioComando : IRequest<Result<int>>;

public sealed class ProcesarRecordatoriosUsuarioHandler(
    IFormioDbContext db, ServicioRecordatorios recordatorios, ServicioRacha racha, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ProcesarRecordatoriosUsuarioComando, Result<int>>
{
    public async Task<Result<int>> Handle(ProcesarRecordatoriosUsuarioComando request, CancellationToken cancellationToken)
    {
        var hoy = reloj.Hoy;
        if (!await db.Recordatorios.AnyAsync(r => r.UsuarioId == usuario.Id && r.Fecha == hoy, cancellationToken))
        {
            await recordatorios.GenerarDelDiaAsync(hoy, cancellationToken);
            await racha.RecalcularAsync(cancellationToken);
            await racha.RecalcularActividadAsync(cancellationToken);
        }

        var ahora = reloj.Ahora;
        var vencidos = await db.Recordatorios.AsNoTracking()
            .Where(r => r.UsuarioId == usuario.Id && r.Fecha == hoy && r.Estado == EstadoRecordatorio.Pendiente && r.FechaHoraProgramada <= ahora)
            .OrderBy(r => r.FechaHoraProgramada)
            .Select(r => r.Tipo)
            .ToListAsync(cancellationToken);

        var notificados = 0;
        foreach (var tipo in vencidos)
        {
            if (await recordatorios.VerificarAsync(tipo, cancellationToken))
            {
                notificados++;
            }
        }

        return notificados;
    }
}

public sealed class ReprogramarRecordatoriosHandler(IFormioDbContext db, IReloj reloj)
    : INotificationHandler<PerfilActualizadoEvent>
{
    public async Task Handle(PerfilActualizadoEvent notification, CancellationToken cancellationToken)
    {
        var perfil = await db.Perfiles.FirstOrDefaultAsync(p => p.Id == notification.PerfilId, cancellationToken);
        if (perfil is null)
        {
            return;
        }

        var hoy = reloj.Hoy;
        var deHoy = await db.Recordatorios.Where(r => r.UsuarioId == perfil.UsuarioId && r.Fecha == hoy).ToListAsync(cancellationToken);
        foreach (var recordatorio in deHoy)
        {
            recordatorio.Reprogramar(ServicioRecordatorios.HoraDe(perfil, recordatorio.Tipo));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
