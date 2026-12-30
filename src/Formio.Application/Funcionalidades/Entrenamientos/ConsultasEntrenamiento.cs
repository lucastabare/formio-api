using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Entrenamientos;

public sealed class SesionResumenDto
{
    public Guid Id { get; init; }
    public DateOnly Fecha { get; init; }
    public string CodigoRutina { get; init; } = string.Empty;
    public int Semana { get; init; }
    public EstadoSesion Estado { get; init; }
    public DateTime FechaHoraInicio { get; init; }
    public DateTime? FechaHoraFin { get; init; }
    public int CantidadSeries { get; init; }
    public decimal VolumenKg { get; init; }
}

public sealed record ListarSesionesConsulta(DateOnly? Desde, DateOnly? Hasta) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<IReadOnlyList<SesionResumenDto>>>;

public sealed class ListarSesionesHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ListarSesionesConsulta, Result<IReadOnlyList<SesionResumenDto>>>
{
    private const string Sql = """
        SELECT s.`Id`, s.`Fecha`, s.`CodigoRutina`, s.`Semana`, s.`Estado`, s.`FechaHoraInicio`, s.`FechaHoraFin`,
               COUNT(se.`Id`) AS `CantidadSeries`,
               COALESCE(SUM(COALESCE(se.`PesoKg`, 0) * COALESCE(se.`Reps`, 0)), 0) AS `VolumenKg`
        FROM `SesionesEntrenamiento` s
        LEFT JOIN `SeriesEntrenamiento` se ON se.`SesionId` = s.`Id`
        WHERE s.`UsuarioId` = @UsuarioId AND s.`Fecha` BETWEEN @Desde AND @Hasta
        GROUP BY s.`Id`, s.`Fecha`, s.`CodigoRutina`, s.`Semana`, s.`Estado`, s.`FechaHoraInicio`, s.`FechaHoraFin`
        ORDER BY s.`FechaHoraInicio` DESC
        """;

    public async Task<Result<IReadOnlyList<SesionResumenDto>>> Handle(ListarSesionesConsulta request, CancellationToken cancellationToken)
    {
        var hasta = request.Hasta ?? reloj.Hoy;
        var desde = request.Desde ?? hasta.AddDays(-90);
        return Result.Exito(await lectura.ListarAsync<SesionResumenDto>(Sql, new { UsuarioId = usuario.Id, Desde = desde, Hasta = hasta }, cancellationToken));
    }
}

public sealed class RachaDto
{
    public int Actual { get; init; }
    public int Mejor { get; init; }
    public DateOnly? UltimaFecha { get; init; }
}

public sealed record ObtenerRachaConsulta : IRequest<Result<RachaDto>>;

public sealed class ObtenerRachaHandler(ILectura lectura, IUsuarioActual usuario) : IRequestHandler<ObtenerRachaConsulta, Result<RachaDto>>
{
    public const string Sql = "SELECT `Actual`, `Mejor`, `UltimaFecha` FROM `Rachas` WHERE `UsuarioId` = @UsuarioId AND `Tipo` = 1";

    public async Task<Result<RachaDto>> Handle(ObtenerRachaConsulta request, CancellationToken cancellationToken) =>
        await lectura.PrimeroAsync<RachaDto>(Sql, new { UsuarioId = usuario.Id }, cancellationToken) ?? new RachaDto();
}

public sealed class SesionEjercicioDto
{
    public Guid SesionId { get; init; }
    public DateOnly Fecha { get; init; }
    public decimal? MejorPesoKg { get; init; }
    public int RepsTotales { get; init; }
    public decimal VolumenKg { get; init; }
    public int Series { get; init; }
}

public sealed record HistorialEjercicioDto(Guid EjercicioId, decimal? MejorPesoHistoricoKg, IReadOnlyList<SesionEjercicioDto> Sesiones);

public sealed record HistorialEjercicioConsulta(Guid EjercicioId) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<HistorialEjercicioDto>>;

public sealed class HistorialEjercicioValidador : AbstractValidator<HistorialEjercicioConsulta>
{
    public HistorialEjercicioValidador() => RuleFor(x => x.EjercicioId).NotEmpty();
}

public sealed class HistorialEjercicioHandler(ILectura lectura, IUsuarioActual usuario) : IRequestHandler<HistorialEjercicioConsulta, Result<HistorialEjercicioDto>>
{
    private const string Sql = """
        SELECT `SesionId`, `Fecha`, `MejorPesoKg`, `RepsTotales`, `VolumenKg`, `Series`
        FROM `vw_HistorialEjercicio`
        WHERE `UsuarioId` = @UsuarioId AND `EjercicioId` = @EjercicioId
        ORDER BY `Fecha`
        """;

    public async Task<Result<HistorialEjercicioDto>> Handle(HistorialEjercicioConsulta request, CancellationToken cancellationToken)
    {
        var existe = await lectura.EscalarAsync<int>(
            "SELECT COUNT(*) FROM `Ejercicios` WHERE `Id` = @Id", new { Id = request.EjercicioId }, cancellationToken);
        if (existe == 0)
        {
            return Error.NoEncontrado(CodigosError.EjercicioNoEncontrado, "No existe ese ejercicio.");
        }

        var sesiones = await lectura.ListarAsync<SesionEjercicioDto>(Sql, new { UsuarioId = usuario.Id, request.EjercicioId }, cancellationToken);
        return new HistorialEjercicioDto(request.EjercicioId, sesiones.Max(s => s.MejorPesoKg), sesiones);
    }
}
