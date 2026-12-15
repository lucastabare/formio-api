using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Notificaciones;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Plan;
using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Dashboard;

public sealed record RutinaHoyDto(TipoDia TipoDia, string? Codigo, string? Nombre, bool Completada, Guid? SesionId);

public sealed record RachaHoyDto(int Actual, int Mejor);

public sealed record HoyDto(
    DateOnly Fecha,
    decimal? PesoKg,
    bool PesoCargadoHoy,
    decimal KcalConsumidas,
    int? KcalObjetivo,
    decimal ProteinaG,
    int? ProteinaObjetivoG,
    int CantidadComidas,
    RutinaHoyDto Rutina,
    RachaHoyDto Racha,
    int NotificacionesNoLeidas);

public sealed record ProgresoDto(decimal? KgBajados, decimal? KgParaObjetivo, decimal? ProgresoObjetivoPct, decimal? TendenciaSemanalKg);

public sealed record PuntoTendenciaDto(DateOnly Fecha, decimal? PesoKg, decimal? MediaMovil7, decimal? Kcal);

public sealed record DashboardDto(HoyDto Hoy, ProgresoDto Progreso, IReadOnlyList<PuntoTendenciaDto> Tendencia30Dias);

public sealed record ObtenerDashboardConsulta : IRequest<Result<DashboardDto>>;

public sealed class KcalDiaFila
{
    public DateOnly Fecha { get; init; }
    public decimal KcalConsumidas { get; init; }
    public decimal ProteinaG { get; init; }
    public int CantidadComidas { get; init; }
}

public sealed class ObtenerDashboardHandler(ILectura lectura, ServicioRutinaDelDia rutinas, IReloj reloj)
    : IRequestHandler<ObtenerDashboardConsulta, Result<DashboardDto>>
{
    public const int Dias = 30;

    private const string SqlPesos = """
        SELECT `Id`, `FechaHora`, `PesoKg`, `Nota` FROM `Pesajes`
        WHERE `Fecha` BETWEEN @Desde AND @Hasta ORDER BY `FechaHora`
        """;

    private const string SqlKcal = """
        SELECT `Fecha`, `KcalConsumidas`, `ProteinaG`, `CantidadComidas` FROM `ResumenesDiarios`
        WHERE `Fecha` BETWEEN @Desde AND @Hasta
        """;

    public async Task<Result<DashboardDto>> Handle(ObtenerDashboardConsulta request, CancellationToken cancellationToken)
    {
        var hoy = reloj.Hoy;
        var desde = hoy.AddDays(-(Dias - 1));

        var perfil = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, null, cancellationToken);
        var pesajes = await lectura.ListarAsync<PesajeFila>(
            SqlPesos, new { Desde = desde.AddDays(-(2 * AnalizadorPesos.VentanaDias)), Hasta = hoy }, cancellationToken);
        var kcal = (await lectura.ListarAsync<KcalDiaFila>(SqlKcal, new { Desde = desde, Hasta = hoy }, cancellationToken))
            .ToDictionary(k => k.Fecha);
        var racha = await lectura.PrimeroAsync<RachaDto>(ObtenerRachaHandler.Sql, null, cancellationToken) ?? new RachaDto();
        var noLeidas = await lectura.EscalarAsync<int>(ContarNoLeidasHandler.Sql, null, cancellationToken);
        var rutina = await rutinas.ResolverAsync(hoy, cancellationToken);

        var diarios = AnalizadorPesos.Diarios(pesajes.Select(p => (p.FechaHora, p.PesoKg)));
        var porFecha = diarios.ToDictionary(d => d.Fecha);
        var tendencia = new List<PuntoTendenciaDto>();
        for (var dia = desde; dia <= hoy; dia = dia.AddDays(1))
        {
            tendencia.Add(new PuntoTendenciaDto(
                dia,
                porFecha.TryGetValue(dia, out var peso) ? peso.PesoKg : null,
                AnalizadorPesos.MediaMovilEn(dia, diarios),
                kcal.TryGetValue(dia, out var k) ? k.KcalConsumidas : null));
        }

        var deHoy = kcal.GetValueOrDefault(hoy);
        var hoyDto = new HoyDto(
            hoy,
            perfil?.PesoActualKg,
            porFecha.ContainsKey(hoy),
            deHoy?.KcalConsumidas ?? 0,
            perfil?.KcalObjetivo,
            deHoy?.ProteinaG ?? 0,
            perfil?.ProteinaObjetivoG,
            deHoy?.CantidadComidas ?? 0,
            new RutinaHoyDto(rutina.TipoDia, rutina.Rutina?.Codigo, rutina.Rutina?.Nombre, rutina.EstadoSesion == EstadoSesion.Completada, rutina.SesionId),
            new RachaHoyDto(racha.Actual, racha.Mejor),
            noLeidas);

        return new DashboardDto(
            hoyDto,
            new ProgresoDto(perfil?.KgBajados, perfil?.KgParaObjetivo, perfil?.ProgresoObjetivoPct, AnalizadorPesos.TendenciaSemanal(diarios)),
            tendencia);
    }
}
