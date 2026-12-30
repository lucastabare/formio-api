using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Comidas;

public sealed class ComidaFila
{
    public Guid Id { get; init; }
    public DateOnly Fecha { get; init; }
    public TipoComida Tipo { get; init; }
    public TimeOnly? Hora { get; init; }
    public string? Nota { get; init; }
    public decimal KcalTotal { get; init; }
    public decimal ProteinaG { get; init; }
    public decimal CarbohidratosG { get; init; }
    public decimal GrasaG { get; init; }
}

public sealed class ItemFila
{
    public Guid Id { get; init; }
    public Guid ComidaId { get; init; }
    public Guid? AlimentoId { get; init; }
    public string Descripcion { get; init; } = string.Empty;
    public decimal Gramos { get; init; }
    public decimal Kcal { get; init; }
    public decimal ProteinaG { get; init; }
    public decimal CarbohidratosG { get; init; }
    public decimal GrasaG { get; init; }
    public OrigenItem Origen { get; init; }
}

public sealed record ListarComidasConsulta(DateOnly? Fecha) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<IReadOnlyList<ComidaDto>>>;

public sealed class ListarComidasHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario) : IRequestHandler<ListarComidasConsulta, Result<IReadOnlyList<ComidaDto>>>
{
    private const string SqlComidas = """
        SELECT `Id`, `Fecha`, `Tipo`, `Hora`, `Nota`, `KcalTotal`, `ProteinaG`, `CarbohidratosG`, `GrasaG`
        FROM `Comidas` WHERE `UsuarioId` = @UsuarioId AND `Fecha` = @Fecha ORDER BY `Tipo`, `Hora`
        """;

    private const string SqlItems = """
        SELECT i.`Id`, i.`ComidaId`, i.`AlimentoId`, i.`Descripcion`, i.`Gramos`, i.`Kcal`, i.`ProteinaG`, i.`CarbohidratosG`, i.`GrasaG`, i.`Origen`
        FROM `ComidaItems` i INNER JOIN `Comidas` c ON c.`Id` = i.`ComidaId`
        WHERE c.`UsuarioId` = @UsuarioId AND c.`Fecha` = @Fecha
        """;

    public async Task<Result<IReadOnlyList<ComidaDto>>> Handle(ListarComidasConsulta request, CancellationToken cancellationToken)
    {
        var parametros = new { UsuarioId = usuario.Id, Fecha = request.Fecha ?? reloj.Hoy };
        var comidas = await lectura.ListarAsync<ComidaFila>(SqlComidas, parametros, cancellationToken);
        var items = (await lectura.ListarAsync<ItemFila>(SqlItems, parametros, cancellationToken)).ToLookup(i => i.ComidaId);

        return Result.Exito<IReadOnlyList<ComidaDto>>(comidas.Select(c => new ComidaDto(
            c.Id, c.Fecha, c.Tipo, c.Hora, c.Nota, c.KcalTotal, c.ProteinaG, c.CarbohidratosG, c.GrasaG,
            items[c.Id].Select(i => new ItemDto(i.Id, i.AlimentoId, i.Descripcion, i.Gramos, i.Kcal, i.ProteinaG, i.CarbohidratosG, i.GrasaG, i.Origen)).ToList()))
            .ToList());
    }
}

public sealed record NutrientesDto(decimal Kcal, decimal ProteinaG, decimal CarbohidratosG, decimal GrasaG);

public sealed record ObjetivoDiaDto(int? Kcal, int? ProteinaG);

public sealed record KcalPorTipoDto(TipoComida Tipo, decimal Kcal);

public sealed record ResumenDiaDto(
    DateOnly Fecha,
    NutrientesDto Consumido,
    ObjetivoDiaDto Objetivo,
    decimal? RestanteKcal,
    decimal? RestanteProteinaG,
    int CantidadComidas,
    IReadOnlyList<KcalPorTipoDto> PorTipo);

public sealed class KcalPorTipoFila
{
    public TipoComida Tipo { get; init; }
    public decimal Kcal { get; init; }
}

public sealed class ResumenFila
{
    public decimal KcalConsumidas { get; init; }
    public decimal ProteinaG { get; init; }
    public decimal CarbohidratosG { get; init; }
    public decimal GrasaG { get; init; }
    public int CantidadComidas { get; init; }
    public int? KcalObjetivo { get; init; }
    public int? ProteinaObjetivoG { get; init; }
}

public sealed record ResumenDiaConsulta(DateOnly? Fecha) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<ResumenDiaDto>>;

public sealed class ResumenDiaHandler(ILectura lectura, IReloj reloj, IUsuarioActual usuario) : IRequestHandler<ResumenDiaConsulta, Result<ResumenDiaDto>>
{
    private const string SqlResumen = """
        SELECT `KcalConsumidas`, `ProteinaG`, `CarbohidratosG`, `GrasaG`, `CantidadComidas`, `KcalObjetivo`, `ProteinaObjetivoG`
        FROM `ResumenesDiarios` WHERE `UsuarioId` = @UsuarioId AND `Fecha` = @Fecha
        """;

    private const string SqlPorTipo = """
        SELECT `Tipo`, SUM(`KcalTotal`) AS `Kcal` FROM `Comidas` WHERE `UsuarioId` = @UsuarioId AND `Fecha` = @Fecha GROUP BY `Tipo` ORDER BY `Tipo`
        """;

    public async Task<Result<ResumenDiaDto>> Handle(ResumenDiaConsulta request, CancellationToken cancellationToken)
    {
        var fecha = request.Fecha ?? reloj.Hoy;
        var resumen = await lectura.PrimeroAsync<ResumenFila>(SqlResumen, new { UsuarioId = usuario.Id, Fecha = fecha }, cancellationToken) ?? new ResumenFila();
        var porTipo = await lectura.ListarAsync<KcalPorTipoFila>(SqlPorTipo, new { UsuarioId = usuario.Id, Fecha = fecha }, cancellationToken);

        var kcalObjetivo = resumen.KcalObjetivo;
        var proteinaObjetivo = resumen.ProteinaObjetivoG;
        if (kcalObjetivo is null || proteinaObjetivo is null)
        {
            var perfil = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, new { UsuarioId = usuario.Id }, cancellationToken);
            kcalObjetivo ??= perfil?.KcalObjetivo;
            proteinaObjetivo ??= perfil?.ProteinaObjetivoG;
        }

        return new ResumenDiaDto(
            fecha,
            new NutrientesDto(resumen.KcalConsumidas, resumen.ProteinaG, resumen.CarbohidratosG, resumen.GrasaG),
            new ObjetivoDiaDto(kcalObjetivo, proteinaObjetivo),
            kcalObjetivo is null ? null : kcalObjetivo.Value - resumen.KcalConsumidas,
            proteinaObjetivo is null ? null : proteinaObjetivo.Value - resumen.ProteinaG,
            resumen.CantidadComidas,
            porTipo.Select(p => new KcalPorTipoDto(p.Tipo, p.Kcal)).ToList());
    }
}
