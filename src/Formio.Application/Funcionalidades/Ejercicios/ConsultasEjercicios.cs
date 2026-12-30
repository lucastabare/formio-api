using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Ejercicios;

public sealed class EjercicioFila
{
    public Guid Id { get; init; }
    public string IdExterno { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string? NombreEs { get; init; }
    public string? GrupoMuscular { get; init; }
    public string? GrupoMuscularEs { get; init; }
    public string? MusculosSecundarios { get; init; }
    public string? Equipamiento { get; init; }
    public string? EquipamientoEs { get; init; }
    public string? Nivel { get; init; }
    public string? Categoria { get; init; }
    public string? Mecanica { get; init; }
    public string? Instrucciones { get; init; }
    public string? InstruccionesEs { get; init; }
    public string? Imagen1Key { get; init; }
    public string? Imagen2Key { get; init; }
    public OrigenEjercicio Origen { get; init; } = OrigenEjercicio.Catalogo;
    public Guid? CreadoPorId { get; init; }
    public string? CreadorNombre { get; init; }
    public string? CreadorApellido { get; init; }

    public PersonaRefDto? CreadoPor() =>
        CreadoPorId is { } id && CreadorNombre is not null ? new PersonaRefDto(id, CreadorNombre, CreadorApellido ?? string.Empty) : null;
}

/// <summary>
/// <c>imagen</c> es la primera (la usa la app desde siempre); <c>miniatura</c> es la misma, con el nombre de la web.
/// </summary>
public sealed record EjercicioResumenDto(
    Guid Id,
    string Nombre,
    string NombreOriginal,
    string? GrupoMuscular,
    string? Equipamiento,
    string? Imagen,
    OrigenEjercicio Origen,
    string? Miniatura,
    IReadOnlyList<string> Imagenes,
    PersonaRefDto? CreadoPor);

public sealed record EjercicioDto(
    Guid Id,
    string IdExterno,
    string Nombre,
    string NombreOriginal,
    string? GrupoMuscular,
    IReadOnlyList<string> MusculosSecundarios,
    string? Equipamiento,
    string? Nivel,
    string? Categoria,
    string? Mecanica,
    IReadOnlyList<string> Instrucciones,
    bool InstruccionesTraducidas,
    IReadOnlyList<string> Imagenes,
    OrigenEjercicio Origen,
    PersonaRefDto? CreadoPor,
    bool Editable);

public sealed record OpcionFiltroDto(string Valor, string Etiqueta);

public sealed record FiltrosEjerciciosDto(IReadOnlyList<OpcionFiltroDto> GruposMusculares, IReadOnlyList<OpcionFiltroDto> Equipamientos);

internal static class SqlEjercicios
{
    public const string Columnas = """
        e.`Id`, e.`IdExterno`, e.`Nombre`, e.`NombreEs`, e.`GrupoMuscular`, e.`GrupoMuscularEs`, e.`MusculosSecundarios`,
        e.`Equipamiento`, e.`EquipamientoEs`, e.`Nivel`, e.`Categoria`, e.`Mecanica`, e.`Instrucciones`, e.`InstruccionesEs`,
        e.`Imagen1Key`, e.`Imagen2Key`, e.`Origen`, e.`CreadoPorId`, u.`Nombre` AS `CreadorNombre`, u.`Apellido` AS `CreadorApellido`
        """;

    public const string Desde = "FROM `Ejercicios` e LEFT JOIN `Usuarios` u ON u.`Id` = e.`CreadoPorId`";

    public static IReadOnlyList<string> Imagenes(IAlmacenObjetos almacen, string? imagen1, string? imagen2) =>
        new[] { almacen.UrlPublica(imagen1), almacen.UrlPublica(imagen2) }.OfType<string>().ToList();

    /// <summary>El admin edita todo (los del catálogo, solo los textos en español); el profe, sus propios.</summary>
    public static bool Editable(IUsuarioActual actual, OrigenEjercicio origen, Guid? creadoPorId) =>
        actual.EsAdmin || (actual.EsProfe && origen == OrigenEjercicio.Propio && creadoPorId == actual.Id);

    public static IReadOnlyList<string> Lineas(string? texto, char separador) =>
        string.IsNullOrWhiteSpace(texto)
            ? []
            : texto.Split(separador, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public sealed record BuscarEjerciciosConsulta(
    string? Buscar,
    string? GrupoMuscular,
    string? Equipamiento,
    int Pagina = 1,
    int Tamanio = 30,
    OrigenEjercicio? Origen = null) : IRequest<Result<Paginado<EjercicioResumenDto>>>;

public sealed class BuscarEjerciciosValidador : AbstractValidator<BuscarEjerciciosConsulta>
{
    public BuscarEjerciciosValidador()
    {
        RuleFor(x => x.Buscar).MaximumLength(100);
        RuleFor(x => x.GrupoMuscular).MaximumLength(60);
        RuleFor(x => x.Equipamiento).MaximumLength(60);
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Tamanio).InclusiveBetween(1, 100);
    }
}

public sealed class BuscarEjerciciosHandler(ILectura lectura, IAlmacenObjetos almacen, ServicioVisibilidad visibilidad)
    : IRequestHandler<BuscarEjerciciosConsulta, Result<Paginado<EjercicioResumenDto>>>
{
    private const string Filtro = $"""
        WHERE {AlcanceEjercicios.Sql}
          AND (@Origen IS NULL OR e.`Origen` = @Origen)
          AND (@Buscar IS NULL OR e.`Nombre` LIKE @Buscar OR e.`NombreEs` LIKE @Buscar)
          AND (@Grupo IS NULL OR e.`GrupoMuscular` = @Grupo OR e.`GrupoMuscularEs` = @Grupo)
          AND (@Equipo IS NULL OR e.`Equipamiento` = @Equipo OR e.`EquipamientoEs` = @Equipo)
        """;

    public async Task<Result<Paginado<EjercicioResumenDto>>> Handle(BuscarEjerciciosConsulta request, CancellationToken cancellationToken)
    {
        var alcance = await visibilidad.AlcanceEjerciciosAsync(cancellationToken);
        var parametros = new
        {
            alcance.Todos,
            ProfeVisible = alcance.Profe,
            Origen = (int?)request.Origen,
            Buscar = string.IsNullOrWhiteSpace(request.Buscar) ? null : $"%{request.Buscar.Trim()}%",
            Grupo = string.IsNullOrWhiteSpace(request.GrupoMuscular) ? null : request.GrupoMuscular.Trim(),
            Equipo = string.IsNullOrWhiteSpace(request.Equipamiento) ? null : request.Equipamiento.Trim(),
            Saltear = (request.Pagina - 1) * request.Tamanio,
            request.Tamanio
        };

        var total = await lectura.EscalarAsync<int>($"SELECT COUNT(*) FROM `Ejercicios` e {Filtro}", parametros, cancellationToken);
        var filas = await lectura.ListarAsync<EjercicioFila>(
            $"""
            SELECT {SqlEjercicios.Columnas}
            {SqlEjercicios.Desde} {Filtro}
            ORDER BY COALESCE(e.`NombreEs`, e.`Nombre`), e.`Id`
            LIMIT @Tamanio OFFSET @Saltear
            """,
            parametros,
            cancellationToken);

        var items = filas.Select(f =>
        {
            var imagenes = SqlEjercicios.Imagenes(almacen, f.Imagen1Key, f.Imagen2Key);
            return new EjercicioResumenDto(
                f.Id, f.NombreEs ?? f.Nombre, f.Nombre, f.GrupoMuscularEs ?? f.GrupoMuscular, f.EquipamientoEs ?? f.Equipamiento,
                almacen.UrlPublica(f.Imagen1Key), f.Origen, imagenes.FirstOrDefault(), imagenes, f.CreadoPor());
        }).ToList();
        return new Paginado<EjercicioResumenDto>(items, total, request.Pagina, request.Tamanio);
    }
}

public sealed record FiltrosEjerciciosConsulta : IRequest<Result<FiltrosEjerciciosDto>>;

public sealed class OpcionFila
{
    public string Valor { get; init; } = string.Empty;
}

/// <summary>Grupos musculares y equipamientos de los ejercicios visibles, en español (el valor sirve para filtrar).</summary>
public sealed class FiltrosEjerciciosHandler(ILectura lectura, ServicioVisibilidad visibilidad)
    : IRequestHandler<FiltrosEjerciciosConsulta, Result<FiltrosEjerciciosDto>>
{
    public async Task<Result<FiltrosEjerciciosDto>> Handle(FiltrosEjerciciosConsulta request, CancellationToken cancellationToken)
    {
        var alcance = await visibilidad.AlcanceEjerciciosAsync(cancellationToken);
        var parametros = new { alcance.Todos, ProfeVisible = alcance.Profe };
        var grupos = await lectura.ListarAsync<OpcionFila>(
            $"""
            SELECT DISTINCT COALESCE(e.`GrupoMuscularEs`, e.`GrupoMuscular`) AS `Valor` FROM `Ejercicios` e
            WHERE {AlcanceEjercicios.Sql} AND COALESCE(e.`GrupoMuscularEs`, e.`GrupoMuscular`) IS NOT NULL ORDER BY `Valor`
            """, parametros, cancellationToken);
        var equipos = await lectura.ListarAsync<OpcionFila>(
            $"""
            SELECT DISTINCT COALESCE(e.`EquipamientoEs`, e.`Equipamiento`) AS `Valor` FROM `Ejercicios` e
            WHERE {AlcanceEjercicios.Sql} AND COALESCE(e.`EquipamientoEs`, e.`Equipamiento`) IS NOT NULL ORDER BY `Valor`
            """, parametros, cancellationToken);
        return new FiltrosEjerciciosDto(
            grupos.Select(g => new OpcionFiltroDto(g.Valor, Etiqueta(g.Valor))).ToList(),
            equipos.Select(g => new OpcionFiltroDto(g.Valor, Etiqueta(g.Valor))).ToList());
    }

    private static string Etiqueta(string valor) => valor.Length == 0 ? valor : char.ToUpperInvariant(valor[0]) + valor[1..];
}

public sealed record ObtenerEjercicioConsulta(Guid Id) : IRequest<Result<EjercicioDto>>;

public sealed class ObtenerEjercicioHandler(ILectura lectura, IAlmacenObjetos almacen, ServicioVisibilidad visibilidad, IUsuarioActual actual)
    : IRequestHandler<ObtenerEjercicioConsulta, Result<EjercicioDto>>
{
    private const string Sql = $"""
        SELECT {SqlEjercicios.Columnas}
        {SqlEjercicios.Desde}
        WHERE e.`Id` = @Id AND {AlcanceEjercicios.Sql}
        """;

    public async Task<Result<EjercicioDto>> Handle(ObtenerEjercicioConsulta request, CancellationToken cancellationToken)
    {
        var alcance = await visibilidad.AlcanceEjerciciosAsync(cancellationToken);
        var f = await lectura.PrimeroAsync<EjercicioFila>(Sql, new { request.Id, alcance.Todos, ProfeVisible = alcance.Profe }, cancellationToken);
        if (f is null)
        {
            return Error.NoEncontrado(CodigosError.EjercicioNoEncontrado, "No existe ese ejercicio.");
        }

        var instrucciones = f.InstruccionesEs ?? f.Instrucciones;
        return new EjercicioDto(
            f.Id,
            f.IdExterno,
            f.NombreEs ?? f.Nombre,
            f.Nombre,
            f.GrupoMuscularEs ?? f.GrupoMuscular,
            SqlEjercicios.Lineas(f.MusculosSecundarios, ',').Select(m => GlosarioEjercicios.Musculo(m)!).ToList(),
            f.EquipamientoEs ?? f.Equipamiento,
            f.Nivel,
            f.Categoria,
            f.Mecanica,
            SqlEjercicios.Lineas(instrucciones, '\n'),
            f.InstruccionesEs is not null,
            SqlEjercicios.Imagenes(almacen, f.Imagen1Key, f.Imagen2Key),
            f.Origen,
            f.CreadoPor(),
            SqlEjercicios.Editable(actual, f.Origen, f.CreadoPorId));
    }
}
