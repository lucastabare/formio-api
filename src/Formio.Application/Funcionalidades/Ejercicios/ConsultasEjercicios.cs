using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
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
}

public sealed record EjercicioResumenDto(Guid Id, string Nombre, string NombreOriginal, string? GrupoMuscular, string? Equipamiento, string? Imagen);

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
    IReadOnlyList<string> Imagenes);

public sealed record BuscarEjerciciosConsulta(string? Buscar, string? GrupoMuscular, string? Equipamiento, int Pagina = 1, int Tamanio = 30)
    : IRequest<Result<Paginado<EjercicioResumenDto>>>;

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

public sealed class BuscarEjerciciosHandler(ILectura lectura, IAlmacenObjetos almacen)
    : IRequestHandler<BuscarEjerciciosConsulta, Result<Paginado<EjercicioResumenDto>>>
{
    private const string Filtro = """
        WHERE (@Buscar IS NULL OR `Nombre` LIKE @Buscar OR `NombreEs` LIKE @Buscar)
          AND (@Grupo IS NULL OR `GrupoMuscular` = @Grupo OR `GrupoMuscularEs` = @Grupo)
          AND (@Equipo IS NULL OR `Equipamiento` = @Equipo OR `EquipamientoEs` = @Equipo)
        """;

    public async Task<Result<Paginado<EjercicioResumenDto>>> Handle(BuscarEjerciciosConsulta request, CancellationToken cancellationToken)
    {
        var parametros = new
        {
            Buscar = string.IsNullOrWhiteSpace(request.Buscar) ? null : $"%{request.Buscar.Trim()}%",
            Grupo = string.IsNullOrWhiteSpace(request.GrupoMuscular) ? null : request.GrupoMuscular.Trim(),
            Equipo = string.IsNullOrWhiteSpace(request.Equipamiento) ? null : request.Equipamiento.Trim(),
            Saltear = (request.Pagina - 1) * request.Tamanio,
            request.Tamanio
        };

        var total = await lectura.EscalarAsync<int>($"SELECT COUNT(*) FROM `Ejercicios` {Filtro}", parametros, cancellationToken);
        var filas = await lectura.ListarAsync<EjercicioFila>(
            $"""
            SELECT `Id`, `IdExterno`, `Nombre`, `NombreEs`, `GrupoMuscular`, `GrupoMuscularEs`, `Equipamiento`, `EquipamientoEs`, `Imagen1Key`
            FROM `Ejercicios` {Filtro}
            ORDER BY COALESCE(`NombreEs`, `Nombre`)
            LIMIT @Tamanio OFFSET @Saltear
            """,
            parametros,
            cancellationToken);

        var items = filas.Select(f => new EjercicioResumenDto(
            f.Id, f.NombreEs ?? f.Nombre, f.Nombre, f.GrupoMuscularEs ?? f.GrupoMuscular,
            f.EquipamientoEs ?? f.Equipamiento, almacen.UrlPublica(f.Imagen1Key))).ToList();
        return new Paginado<EjercicioResumenDto>(items, total, request.Pagina, request.Tamanio);
    }
}

public sealed record ObtenerEjercicioConsulta(Guid Id) : IRequest<Result<EjercicioDto>>;

public sealed class ObtenerEjercicioHandler(ILectura lectura, IAlmacenObjetos almacen)
    : IRequestHandler<ObtenerEjercicioConsulta, Result<EjercicioDto>>
{
    private const string Sql = """
        SELECT `Id`, `IdExterno`, `Nombre`, `NombreEs`, `GrupoMuscular`, `GrupoMuscularEs`, `MusculosSecundarios`,
               `Equipamiento`, `EquipamientoEs`, `Nivel`, `Categoria`, `Mecanica`, `Instrucciones`, `InstruccionesEs`,
               `Imagen1Key`, `Imagen2Key`
        FROM `Ejercicios`
        WHERE `Id` = @Id
        """;

    public async Task<Result<EjercicioDto>> Handle(ObtenerEjercicioConsulta request, CancellationToken cancellationToken)
    {
        var f = await lectura.PrimeroAsync<EjercicioFila>(Sql, new { request.Id }, cancellationToken);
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
            Lineas(f.MusculosSecundarios, ',').Select(m => GlosarioEjercicios.Musculo(m)!).ToList(),
            f.EquipamientoEs ?? f.Equipamiento,
            f.Nivel,
            f.Categoria,
            f.Mecanica,
            Lineas(instrucciones, '\n'),
            f.InstruccionesEs is not null,
            new[] { almacen.UrlPublica(f.Imagen1Key), almacen.UrlPublica(f.Imagen2Key) }.Where(u => u is not null).Select(u => u!).ToList());
    }

    private static IReadOnlyList<string> Lineas(string? texto, char separador) =>
        string.IsNullOrWhiteSpace(texto)
            ? []
            : texto.Split(separador, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
