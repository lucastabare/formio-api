using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using Formio.Domain.Gimnasio;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Cinta;

public sealed record RegistrarSesionCintaComando(
    DateTime? FechaHoraInicio,
    int Minutos,
    decimal VelocidadKmh,
    decimal InclinacionPct,
    string? Nota) : IRequest<Result<SesionCintaDto>>;

public sealed class RegistrarSesionCintaValidador : AbstractValidator<RegistrarSesionCintaComando>
{
    public RegistrarSesionCintaValidador(IReloj reloj)
    {
        RuleFor(x => x.Minutos).InclusiveBetween(1, 180);
        RuleFor(x => x.VelocidadKmh).InclusiveBetween(0.5m, PlanCinta.VelocidadMaximaKmh)
            .WithMessage("La velocidad va de 0,5 a 4,5 km/h: la cinta es para caminar, no para correr.");
        RuleFor(x => x.InclinacionPct).InclusiveBetween(0m, 15m);
        RuleFor(x => x.Nota).MaximumLength(500);
        RuleFor(x => x.FechaHoraInicio)
            .Must(f => f is null || f.Value <= reloj.Ahora.AddMinutes(5))
            .WithMessage("La fecha y hora no puede ser futura.");
    }
}

public sealed class RegistrarSesionCintaHandler(IFormioDbContext db, ServicioActividad actividad, IReloj reloj)
    : IRequestHandler<RegistrarSesionCintaComando, Result<SesionCintaDto>>
{
    public async Task<Result<SesionCintaDto>> Handle(RegistrarSesionCintaComando request, CancellationToken cancellationToken)
    {
        var inicio = request.FechaHoraInicio ?? reloj.Ahora.AddMinutes(-request.Minutos);
        var peso = await actividad.PesoParaAsync(DateOnly.FromDateTime(inicio), cancellationToken);
        if (peso is null)
        {
            return Error.Conflicto(CodigosError.SinPeso, "Cargá tu peso antes de registrar la cinta: las kcal se calculan con él.");
        }

        var sesion = SesionCinta.Registrar(
            inicio, request.Minutos, request.VelocidadKmh, request.InclinacionPct, peso.Value, request.Nota, reloj.UtcAhora);
        db.SesionesCinta.Add(sesion);
        await db.SaveChangesAsync(cancellationToken);
        return SesionCintaDto.De(sesion);
    }
}

public sealed record ObtenerCintaHoyConsulta : IRequest<Result<CintaHoyDto>>;

public sealed class ObtenerCintaHoyHandler(ServicioCinta cinta, IReloj reloj) : IRequestHandler<ObtenerCintaHoyConsulta, Result<CintaHoyDto>>
{
    public async Task<Result<CintaHoyDto>> Handle(ObtenerCintaHoyConsulta request, CancellationToken cancellationToken) =>
        await cinta.HoyAsync(reloj.Hoy, cancellationToken);
}

public sealed record SemanaHistorialCintaDto(DateOnly Inicio, int Numero, int Nivel, int DiasCompletos, bool Completa, int Minutos, decimal Kcal);

public sealed record HistorialCintaDto(
    DateOnly Desde,
    DateOnly Hasta,
    IReadOnlyList<SesionCintaDto> Sesiones,
    IReadOnlyList<SemanaHistorialCintaDto> Semanas,
    int TotalMinutos,
    decimal TotalKcal);

public sealed record ObtenerHistorialCintaConsulta(DateOnly? Desde, DateOnly? Hasta) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<HistorialCintaDto>>;

public sealed class ObtenerHistorialCintaValidador : AbstractValidator<ObtenerHistorialCintaConsulta>
{
    public ObtenerHistorialCintaValidador()
    {
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Desde <= x.Hasta)
            .WithName("desde").WithMessage("'desde' tiene que ser anterior o igual a 'hasta'.");
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Hasta.Value.DayNumber - x.Desde.Value.DayNumber < 366)
            .WithName("desde").WithMessage("El rango no puede superar los 366 días.");
    }
}

public sealed class ObtenerHistorialCintaHandler(IFormioDbContext db, ServicioCinta cinta, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ObtenerHistorialCintaConsulta, Result<HistorialCintaDto>>
{
    public const int DiasPorDefecto = 30;

    public async Task<Result<HistorialCintaDto>> Handle(ObtenerHistorialCintaConsulta request, CancellationToken cancellationToken)
    {
        var hasta = request.Hasta ?? reloj.Hoy;
        var desde = request.Desde ?? hasta.AddDays(-(DiasPorDefecto - 1));
        var lunes = PlanCinta.Lunes(desde);
        var finSemana = PlanCinta.Lunes(hasta).AddDays(6);

        // Se cargan las semanas enteras para que los totales por semana no queden cortados por el rango.
        var sesiones = (await db.SesionesCinta.AsNoTracking()
                .Where(s => s.UsuarioId == usuario.Id && s.Fecha >= lunes && s.Fecha <= finSemana)
                .ToListAsync(cancellationToken))
            .OrderBy(s => s.FechaHoraInicio)
            .ToList();
        var estado = await cinta.EstadoAsync(finSemana, cancellationToken);

        var enRango = sesiones.Where(s => s.Fecha >= desde && s.Fecha <= hasta).ToList();
        var semanas = estado.Semanas
            .Where(s => s.Fin >= desde && s.Inicio <= hasta)
            .Select(s => new SemanaHistorialCintaDto(
                s.Inicio, s.Numero, s.Nivel, s.DiasCompletos, s.Completa, s.Minutos,
                sesiones.Where(x => x.Fecha >= s.Inicio && x.Fecha <= s.Fin).Sum(x => x.KcalEstimadas)))
            .ToList();

        return new HistorialCintaDto(
            desde,
            hasta,
            enRango.Select(SesionCintaDto.De).ToList(),
            semanas,
            enRango.Sum(s => s.Minutos),
            enRango.Sum(s => s.KcalEstimadas));
    }
}

/// <summary>Kcal quemadas del día en el resumen diario: cinta y gym.</summary>
public sealed class RecalcularActividadDelDiaHandler(ServicioActividad actividad)
    : INotificationHandler<CintaRegistradaEvent>, INotificationHandler<EntrenamientoCompletadoEvent>
{
    public Task Handle(CintaRegistradaEvent notification, CancellationToken cancellationToken) =>
        actividad.RecalcularDiaAsync(notification.Fecha, cancellationToken);

    public Task Handle(EntrenamientoCompletadoEvent notification, CancellationToken cancellationToken) =>
        actividad.RecalcularDiaAsync(notification.Fecha, cancellationToken);
}

public sealed class ActualizarRachaActividadHandler(ServicioRacha racha)
    : INotificationHandler<CintaRegistradaEvent>, INotificationHandler<EntrenamientoCompletadoEvent>
{
    public Task Handle(CintaRegistradaEvent notification, CancellationToken cancellationToken) =>
        racha.RecalcularActividadAsync(cancellationToken);

    public Task Handle(EntrenamientoCompletadoEvent notification, CancellationToken cancellationToken) =>
        racha.RecalcularActividadAsync(cancellationToken);
}

/// <summary>Con la caminata hecha, el aviso de la daily y el seguimiento del día quedan cumplidos.</summary>
public sealed class MarcarRecordatorioCintaCumplidoHandler(IFormioDbContext db, ServicioRecordatorios recordatorios, IUsuarioActual usuario)
    : INotificationHandler<CintaRegistradaEvent>
{
    public async Task Handle(CintaRegistradaEvent notification, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(usuario.Id, cancellationToken);
        var hayRecordatorios = await db.Recordatorios.AnyAsync(
            r => r.UsuarioId == usuario.Id && r.Fecha == notification.Fecha && (r.Tipo == TipoRecordatorio.Cinta || r.Tipo == TipoRecordatorio.CintaSeguimiento),
            cancellationToken);
        if (perfil is null || (!perfil.EsDiaDaily(notification.Fecha) && !hayRecordatorios))
        {
            return;
        }

        await recordatorios.CumplirAsync(notification.Fecha, TipoRecordatorio.Cinta, cancellationToken);
        await recordatorios.CumplirAsync(notification.Fecha, TipoRecordatorio.CintaSeguimiento, cancellationToken);
    }
}
