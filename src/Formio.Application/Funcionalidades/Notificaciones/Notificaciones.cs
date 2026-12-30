using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Notificaciones;

public sealed class NotificacionDto
{
    public Guid Id { get; init; }
    public TipoNotificacion Tipo { get; init; }
    public string Titulo { get; init; } = string.Empty;
    public string Mensaje { get; init; } = string.Empty;
    public DateTime FechaHora { get; init; }
    public bool Leida { get; init; }
}

public sealed record ListarNotificacionesConsulta(bool SoloNoLeidas, int Pagina = 1, int Tamanio = 20)
    : IRequest<Result<Paginado<NotificacionDto>>>;

public sealed class ListarNotificacionesValidador : AbstractValidator<ListarNotificacionesConsulta>
{
    public ListarNotificacionesValidador()
    {
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Tamanio).InclusiveBetween(1, 100);
    }
}

public sealed class ListarNotificacionesHandler(ILectura lectura, IUsuarioActual usuario)
    : IRequestHandler<ListarNotificacionesConsulta, Result<Paginado<NotificacionDto>>>
{
    private const string Filtro = "WHERE `UsuarioId` = @UsuarioId AND (@SoloNoLeidas = 0 OR `Leida` = 0)";

    public async Task<Result<Paginado<NotificacionDto>>> Handle(ListarNotificacionesConsulta request, CancellationToken cancellationToken)
    {
        var parametros = new
        {
            UsuarioId = usuario.Id,
            SoloNoLeidas = request.SoloNoLeidas ? 1 : 0,
            Saltear = (request.Pagina - 1) * request.Tamanio,
            request.Tamanio
        };

        var total = await lectura.EscalarAsync<int>($"SELECT COUNT(*) FROM `Notificaciones` {Filtro}", parametros, cancellationToken);
        var items = await lectura.ListarAsync<NotificacionDto>(
            $"""
            SELECT `Id`, `Tipo`, `Titulo`, `Mensaje`, `FechaHora`, `Leida`
            FROM `Notificaciones` {Filtro}
            ORDER BY `FechaHora` DESC
            LIMIT @Tamanio OFFSET @Saltear
            """,
            parametros,
            cancellationToken);

        return new Paginado<NotificacionDto>(items, total, request.Pagina, request.Tamanio);
    }
}

public sealed record CantidadNoLeidasDto(int Cantidad);

public sealed record ContarNoLeidasConsulta : IRequest<Result<CantidadNoLeidasDto>>;

public sealed class ContarNoLeidasHandler(ILectura lectura, IUsuarioActual usuario) : IRequestHandler<ContarNoLeidasConsulta, Result<CantidadNoLeidasDto>>
{
    public const string Sql = "SELECT COUNT(*) FROM `Notificaciones` WHERE `UsuarioId` = @UsuarioId AND `Leida` = 0";

    public async Task<Result<CantidadNoLeidasDto>> Handle(ContarNoLeidasConsulta request, CancellationToken cancellationToken) =>
        new CantidadNoLeidasDto(await lectura.EscalarAsync<int>(Sql, new { UsuarioId = usuario.Id }, cancellationToken));
}

public sealed record MarcarNotificacionLeidaComando(Guid Id) : IRequest<Result>;

public sealed class MarcarNotificacionLeidaHandler(IFormioDbContext db, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<MarcarNotificacionLeidaComando, Result>
{
    public async Task<Result> Handle(MarcarNotificacionLeidaComando request, CancellationToken cancellationToken)
    {
        var notificacion = await db.Notificaciones.FirstOrDefaultAsync(n => n.Id == request.Id && n.UsuarioId == usuario.Id, cancellationToken);
        if (notificacion is null)
        {
            return Error.NoEncontrado(CodigosError.NotificacionNoEncontrada, "No existe esa notificación.");
        }

        notificacion.MarcarLeida(reloj.Ahora);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Exito();
    }
}

public sealed record MarcadasDto(int Marcadas);

public sealed record MarcarTodasLeidasComando : IRequest<Result<MarcadasDto>>;

public sealed class MarcarTodasLeidasHandler(IFormioDbContext db, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<MarcarTodasLeidasComando, Result<MarcadasDto>>
{
    public async Task<Result<MarcadasDto>> Handle(MarcarTodasLeidasComando request, CancellationToken cancellationToken)
    {
        var noLeidas = await db.Notificaciones.Where(n => n.UsuarioId == usuario.Id && !n.Leida).ToListAsync(cancellationToken);
        noLeidas.ForEach(n => n.MarcarLeida(reloj.Ahora));
        await db.SaveChangesAsync(cancellationToken);
        return new MarcadasDto(noLeidas.Count);
    }
}

public sealed class NotificarLogroHandler(IFormioDbContext db, IReloj reloj) : INotificationHandler<LogroObtenidoEvent>
{
    public async Task Handle(LogroObtenidoEvent notification, CancellationToken cancellationToken)
    {
        var logro = await db.Logros.FirstOrDefaultAsync(l => l.Id == notification.LogroId, cancellationToken);
        if (logro is null)
        {
            return;
        }

        var notificacion = Notificacion.Crear(TipoNotificacion.Logro, logro.Titulo, logro.Descripcion, reloj.Ahora);
        notificacion.AsignarUsuario(logro.UsuarioId);
        db.Notificaciones.Add(notificacion);
        await db.SaveChangesAsync(cancellationToken);
    }
}
