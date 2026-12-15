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

public sealed class ObtenerRecordatoriosPendientesHandler(ILectura lectura, IReloj reloj)
    : IRequestHandler<ObtenerRecordatoriosPendientesConsulta, Result<IReadOnlyList<RecordatorioPendienteDto>>>
{
    private const string Sql = """
        SELECT r.`Id`, r.`Tipo`, n.`Titulo`, n.`Mensaje`, r.`FechaHoraProgramada`
        FROM `Recordatorios` r
        INNER JOIN `Notificaciones` n ON n.`Id` = r.`NotificacionId`
        WHERE r.`Fecha` = @Hoy AND r.`Estado` = @Notificado AND r.`Entregado` = 0
        ORDER BY r.`FechaHoraProgramada`
        """;

    public async Task<Result<IReadOnlyList<RecordatorioPendienteDto>>> Handle(
        ObtenerRecordatoriosPendientesConsulta request, CancellationToken cancellationToken)
    {
        var filas = await lectura.ListarAsync<RecordatorioPendienteFila>(
            Sql, new { Hoy = reloj.Hoy, Notificado = (int)EstadoRecordatorio.Notificado }, cancellationToken);
        return Result.Exito<IReadOnlyList<RecordatorioPendienteDto>>(
            filas.Select(f => new RecordatorioPendienteDto(f.Id, f.Tipo, f.Titulo, f.Mensaje, f.FechaHoraProgramada)).ToList());
    }
}

public sealed record MarcarRecordatorioEntregadoComando(Guid Id) : IRequest<Result>;

public sealed class MarcarRecordatorioEntregadoHandler(IFormioDbContext db, IReloj reloj)
    : IRequestHandler<MarcarRecordatorioEntregadoComando, Result>
{
    public async Task<Result> Handle(MarcarRecordatorioEntregadoComando request, CancellationToken cancellationToken)
    {
        var recordatorio = await db.Recordatorios.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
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

public sealed class ReprogramarRecordatoriosHandler(IFormioDbContext db, IProgramadorJobs programador, IReloj reloj)
    : INotificationHandler<PerfilActualizadoEvent>
{
    public async Task Handle(PerfilActualizadoEvent notification, CancellationToken cancellationToken)
    {
        var perfil = await db.Perfiles.FirstOrDefaultAsync(p => p.Id == notification.PerfilId, cancellationToken);
        if (perfil is null)
        {
            return;
        }

        programador.ProgramarRecordatorios(perfil);

        var hoy = reloj.Hoy;
        var deHoy = await db.Recordatorios.Where(r => r.Fecha == hoy).ToListAsync(cancellationToken);
        foreach (var recordatorio in deHoy)
        {
            recordatorio.Reprogramar(ServicioRecordatorios.HoraDe(perfil, recordatorio.Tipo));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
