using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Funcionalidades.Comidas;

public sealed record KcalQuemadasDto(decimal Cinta, decimal Gym, decimal Total);

/// <param name="KcalNetas">Consumidas − quemadas. Null los días sin comidas.</param>
/// <param name="BalanceKcal">Netas − objetivo (negativo = por debajo). Null sin comidas o sin objetivo.</param>
public sealed record DiaCaloriasDto(
    DateOnly Fecha,
    int CantidadComidas,
    decimal KcalConsumidas,
    int? KcalObjetivo,
    KcalQuemadasDto KcalQuemadas,
    decimal? KcalNetas,
    decimal? BalanceKcal,
    decimal ProteinaG,
    int? ProteinaObjetivoG);

public sealed record PromedioCaloriasDto(
    decimal KcalConsumidas,
    decimal? KcalObjetivo,
    decimal KcalQuemadas,
    decimal KcalNetas,
    decimal? BalanceKcal,
    decimal ProteinaG,
    decimal? ProteinaObjetivoG);

public sealed record HistorialCaloriasDto(
    DateOnly Desde,
    DateOnly Hasta,
    IReadOnlyList<DiaCaloriasDto> Dias,
    PromedioCaloriasDto? Promedio,
    int DiasConRegistro,
    int DiasTotales);

public sealed record HistorialCaloriasConsulta(DateOnly? Desde, DateOnly? Hasta) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<HistorialCaloriasDto>>;

public sealed class HistorialCaloriasValidador : AbstractValidator<HistorialCaloriasConsulta>
{
    public HistorialCaloriasValidador()
    {
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Desde <= x.Hasta)
            .WithName("desde").WithMessage("'desde' tiene que ser anterior o igual a 'hasta'.");
        RuleFor(x => x).Must(x => x.Desde is null || x.Hasta is null || x.Hasta.Value.DayNumber - x.Desde.Value.DayNumber < HistorialCaloriasHandler.DiasMaximos)
            .WithName("desde").WithMessage("El rango no puede superar los 366 días.");
    }
}

public sealed class ResumenHistorialFila
{
    public DateOnly Fecha { get; init; }
    public decimal KcalConsumidas { get; init; }
    public decimal ProteinaG { get; init; }
    public int CantidadComidas { get; init; }
    public int? KcalObjetivo { get; init; }
    public int? ProteinaObjetivoG { get; init; }
    public decimal KcalQuemadasCinta { get; init; }
    public decimal KcalQuemadasGym { get; init; }
}

public sealed class HistorialCaloriasHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario)
    : IRequestHandler<HistorialCaloriasConsulta, Result<HistorialCaloriasDto>>
{
    public const int DiasMaximos = 366;
    public const int DiasPorDefecto = 30;

    public const string Sql = """
        SELECT `Fecha`, `KcalConsumidas`, `ProteinaG`, `CantidadComidas`, `KcalObjetivo`, `ProteinaObjetivoG`,
               `KcalQuemadasCinta`, `KcalQuemadasGym`
        FROM `ResumenesDiarios`
        WHERE `UsuarioId` = @UsuarioId AND `Fecha` BETWEEN @Desde AND @Hasta
        """;

    public async Task<Result<HistorialCaloriasDto>> Handle(HistorialCaloriasConsulta request, CancellationToken cancellationToken)
    {
        var hasta = request.Hasta ?? reloj.Hoy;
        var desde = request.Desde ?? hasta.AddDays(-(DiasPorDefecto - 1));
        var filas = await lectura.ListarAsync<ResumenHistorialFila>(Sql, new { UsuarioId = usuario.Id, Desde = desde, Hasta = hasta }, cancellationToken);
        var perfil = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, new { UsuarioId = usuario.Id }, cancellationToken);
        return Armar(desde, hasta, filas, perfil?.KcalObjetivo, perfil?.ProteinaObjetivoG);
    }

    /// <summary>
    /// Un día por fecha del rango. El objetivo es el que quedó guardado ese día; si no hay, el actual del perfil.
    /// El promedio solo cuenta los días con al menos una comida.
    /// </summary>
    public static HistorialCaloriasDto Armar(
        DateOnly desde, DateOnly hasta, IEnumerable<ResumenHistorialFila> filas, int? kcalObjetivoPerfil, int? proteinaObjetivoPerfil)
    {
        var porFecha = filas.ToDictionary(f => f.Fecha);
        var dias = new List<DiaCaloriasDto>();
        for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
        {
            var f = porFecha.GetValueOrDefault(dia) ?? new ResumenHistorialFila { Fecha = dia };
            var objetivo = f.KcalObjetivo ?? kcalObjetivoPerfil;
            var quemadas = f.KcalQuemadasCinta + f.KcalQuemadasGym;
            decimal? netas = f.CantidadComidas == 0 ? null : f.KcalConsumidas - quemadas;
            dias.Add(new DiaCaloriasDto(
                dia,
                f.CantidadComidas,
                f.KcalConsumidas,
                objetivo,
                new KcalQuemadasDto(f.KcalQuemadasCinta, f.KcalQuemadasGym, quemadas),
                netas,
                netas is null || objetivo is null ? null : netas.Value - objetivo.Value,
                f.ProteinaG,
                f.ProteinaObjetivoG ?? proteinaObjetivoPerfil));
        }

        var conRegistro = dias.Where(d => d.CantidadComidas > 0).ToList();
        var promedio = conRegistro.Count == 0
            ? null
            : new PromedioCaloriasDto(
                Promedio(conRegistro.Select(d => d.KcalConsumidas))!.Value,
                Promedio(conRegistro.Where(d => d.KcalObjetivo is not null).Select(d => (decimal)d.KcalObjetivo!.Value)),
                Promedio(conRegistro.Select(d => d.KcalQuemadas.Total))!.Value,
                Promedio(conRegistro.Select(d => d.KcalNetas!.Value))!.Value,
                Promedio(conRegistro.Where(d => d.BalanceKcal is not null).Select(d => d.BalanceKcal!.Value)),
                Promedio(conRegistro.Select(d => d.ProteinaG))!.Value,
                Promedio(conRegistro.Where(d => d.ProteinaObjetivoG is not null).Select(d => (decimal)d.ProteinaObjetivoG!.Value)));

        return new HistorialCaloriasDto(desde, hasta, dias, promedio, conRegistro.Count, dias.Count);
    }

    private static decimal? Promedio(IEnumerable<decimal> valores)
    {
        var lista = valores.ToList();
        return lista.Count == 0 ? null : Math.Round(lista.Average(), 1);
    }
}
