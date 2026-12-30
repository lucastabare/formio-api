using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Funcionalidades.Balanza;

public sealed record PuntoDiarioDto(DateOnly Fecha, decimal PesoKg, decimal MediaMovil7);

public sealed record HistorialPesosDto(
    DateOnly Desde,
    DateOnly Hasta,
    IReadOnlyList<PesajeDto> Pesos,
    IReadOnlyList<PuntoDiarioDto> Diario,
    decimal? TendenciaSemanalKg,
    decimal? PesoInicialKg,
    decimal? PesoActualKg,
    decimal? PesoObjetivoKg,
    decimal? KgBajados,
    decimal? KgParaObjetivo,
    decimal? ProgresoObjetivoPct,
    DateOnly? FechaEstimadaObjetivo);

public sealed record ObtenerHistorialPesosConsulta(DateOnly? Desde, DateOnly? Hasta) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<HistorialPesosDto>>;

public sealed class ObtenerHistorialPesosValidador : AbstractValidator<ObtenerHistorialPesosConsulta>
{
    public ObtenerHistorialPesosValidador()
    {
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Desde <= x.Hasta)
            .WithName("desde").WithMessage("'desde' tiene que ser anterior o igual a 'hasta'.");
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Hasta.Value.DayNumber - x.Desde.Value.DayNumber <= 3660)
            .WithName("desde").WithMessage("El rango no puede superar los 10 años.");
    }
}

public sealed class PesajeFila
{
    public Guid Id { get; init; }
    public DateTime FechaHora { get; init; }
    public decimal PesoKg { get; init; }
    public string? Nota { get; init; }
}

public sealed class ObtenerHistorialPesosHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ObtenerHistorialPesosConsulta, Result<HistorialPesosDto>>
{
    public const int DiasPorDefecto = 90;

    private const string SqlPesajes = """
        SELECT `Id`, `FechaHora`, `PesoKg`, `Nota`
        FROM `Pesajes`
        WHERE `UsuarioId` = @UsuarioId AND `Fecha` BETWEEN @Desde AND @Hasta
        ORDER BY `FechaHora`
        """;

    public async Task<Result<HistorialPesosDto>> Handle(ObtenerHistorialPesosConsulta request, CancellationToken cancellationToken)
    {
        var hasta = request.Hasta ?? reloj.Hoy;
        var desde = request.Desde ?? hasta.AddDays(-(DiasPorDefecto - 1));
        var desdeConMargen = desde.AddDays(-(2 * AnalizadorPesos.VentanaDias));

        var pesajes = await lectura.ListarAsync<PesajeFila>(SqlPesajes, new { UsuarioId = usuario.Id, Desde = desdeConMargen, Hasta = hasta }, cancellationToken);
        var perfil = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, new { UsuarioId = usuario.Id }, cancellationToken);

        var diarios = AnalizadorPesos.Diarios(pesajes.Select(p => (p.FechaHora, p.PesoKg)));
        var puntos = AnalizadorPesos.ConMediaMovil(diarios)
            .Where(p => p.Fecha >= desde)
            .Select(p => new PuntoDiarioDto(p.Fecha, p.PesoKg, p.MediaMovil7))
            .ToList();

        var tendencia = AnalizadorPesos.TendenciaSemanal(diarios);

        return new HistorialPesosDto(
            desde,
            hasta,
            pesajes.Where(p => DateOnly.FromDateTime(p.FechaHora) >= desde)
                .Select(p => new PesajeDto(p.Id, p.FechaHora, p.PesoKg, p.Nota)).ToList(),
            puntos,
            tendencia,
            perfil?.PesoInicialKg,
            perfil?.PesoActualKg,
            perfil?.PesoObjetivoKg,
            perfil?.KgBajados,
            perfil?.KgParaObjetivo,
            perfil?.ProgresoObjetivoPct,
            AnalizadorPesos.FechaEstimadaObjetivo(reloj.Hoy, perfil?.KgParaObjetivo, tendencia));
    }
}
