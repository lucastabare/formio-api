using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Balanza;

public sealed record PuntoProgresoDto(DateOnly Fecha, decimal? PesoKg, decimal? MediaMovil7);

public sealed record ProgresoPesoDto(
    DateOnly Desde,
    DateOnly Hasta,
    IReadOnlyList<PuntoProgresoDto> Serie,
    decimal? PesoInicialKg,
    DateOnly? FechaPesoInicial,
    OrigenPesoInicial? OrigenPesoInicial,
    decimal? PesoActualKg,
    decimal? PesoObjetivoKg,
    decimal? KgBajados,
    decimal? KgParaObjetivo,
    decimal? ProgresoObjetivoPct,
    decimal? RitmoSemanalKg,
    DateOnly? FechaEstimadaObjetivo);

public sealed record ObtenerProgresoPesoConsulta(DateOnly? Desde, DateOnly? Hasta) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<ProgresoPesoDto>>;

public sealed class ObtenerProgresoPesoValidador : AbstractValidator<ObtenerProgresoPesoConsulta>
{
    public ObtenerProgresoPesoValidador()
    {
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Desde <= x.Hasta)
            .WithName("desde").WithMessage("'desde' tiene que ser anterior o igual a 'hasta'.");
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Hasta.Value.DayNumber - x.Desde.Value.DayNumber <= ObtenerProgresoPesoHandler.DiasMaximos)
            .WithName("desde").WithMessage("El rango no puede superar los 10 años.");
    }
}

public sealed class ObtenerProgresoPesoHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<ObtenerProgresoPesoConsulta, Result<ProgresoPesoDto>>
{
    public const int DiasMaximos = 3660;
    public const int DiasPorDefecto = 90;

    private const string SqlPesajes = """
        SELECT `Id`, `FechaHora`, `PesoKg`, `Nota`
        FROM `Pesajes`
        WHERE `UsuarioId` = @UsuarioId AND `Fecha` BETWEEN @Desde AND @Hasta
        ORDER BY `FechaHora`
        """;

    public async Task<Result<ProgresoPesoDto>> Handle(ObtenerProgresoPesoConsulta request, CancellationToken cancellationToken)
    {
        var hoy = reloj.Hoy;
        var perfil = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, new { UsuarioId = usuario.Id }, cancellationToken);
        var hasta = request.Hasta ?? hoy;
        var desde = request.Desde ?? perfil?.FechaPesoInicial ?? hasta.AddDays(-(DiasPorDefecto - 1));
        if (desde > hasta)
        {
            desde = hasta;
        }

        if (hasta.DayNumber - desde.DayNumber > DiasMaximos)
        {
            desde = hasta.AddDays(-DiasMaximos);
        }

        // Margen: 6 días antes para la media móvil del primer punto y las 4 semanas del ritmo, que terminan hoy.
        var inicioRitmo = hoy.AddDays(-(AnalizadorPesos.DiasRitmo - 1));
        var cargarDesde = (desde < inicioRitmo ? desde : inicioRitmo).AddDays(-(AnalizadorPesos.VentanaDias - 1));
        var cargarHasta = hasta > hoy ? hasta : hoy;
        var pesajes = await lectura.ListarAsync<PesajeFila>(
            SqlPesajes, new { UsuarioId = usuario.Id, Desde = cargarDesde, Hasta = cargarHasta }, cancellationToken);

        var diarios = AnalizadorPesos.Diarios(pesajes.Select(p => (p.FechaHora, p.PesoKg)));
        var ritmo = AnalizadorPesos.RitmoSemanal(diarios, hoy);
        return new ProgresoPesoDto(
            desde,
            hasta,
            Serie(desde, hasta, diarios),
            perfil?.PesoInicialKg,
            perfil?.PesoInicialKg is null ? null : perfil.FechaPesoInicial,
            perfil?.OrigenPesoInicial,
            perfil?.PesoActualKg,
            perfil?.PesoObjetivoKg,
            perfil?.KgBajados,
            perfil?.KgParaObjetivo,
            perfil?.ProgresoObjetivoPct,
            ritmo,
            AnalizadorPesos.FechaEstimadaObjetivo(hoy, perfil?.KgParaObjetivo, ritmo));
    }

    /// <summary>Un punto por día calendario: el último pesaje del día (o null) y la media de los 7 días que terminan ahí.</summary>
    public static IReadOnlyList<PuntoProgresoDto> Serie(DateOnly desde, DateOnly hasta, IReadOnlyList<PesoDiario> diarios)
    {
        var porFecha = diarios.ToDictionary(d => d.Fecha, d => d.PesoKg);
        var serie = new List<PuntoProgresoDto>(hasta.DayNumber - desde.DayNumber + 1);
        for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
        {
            serie.Add(new PuntoProgresoDto(
                dia,
                porFecha.TryGetValue(dia, out var peso) ? peso : null,
                AnalizadorPesos.MediaMovilEn(dia, diarios)));
        }

        return serie;
    }
}
