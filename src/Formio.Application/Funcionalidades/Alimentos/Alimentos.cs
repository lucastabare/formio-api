using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Alimentos;

public sealed class AlimentoDto
{
    public Guid Id { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string Categoria { get; init; } = string.Empty;
    public decimal KcalPor100g { get; init; }
    public decimal ProteinaPor100g { get; init; }
    public decimal CarbohidratosPor100g { get; init; }
    public decimal GrasaPor100g { get; init; }
    public decimal? FibraPor100g { get; init; }
    public decimal? GramosPorUnidad { get; init; }
    public string? NombreUnidad { get; init; }
    public bool EsPersonalizado { get; init; }

    public const string Columnas = """
        `Id`, `Nombre`, `Categoria`, `KcalPor100g`, `ProteinaPor100g`, `CarbohidratosPor100g`, `GrasaPor100g`,
        `FibraPor100g`, `GramosPorUnidad`, `NombreUnidad`, `EsPersonalizado`
        """;

    public static AlimentoDto Desde(Alimento a) => new()
    {
        Id = a.Id,
        Nombre = a.Nombre,
        Categoria = a.Categoria,
        KcalPor100g = a.KcalPor100g,
        ProteinaPor100g = a.ProteinaPor100g,
        CarbohidratosPor100g = a.CarbohidratosPor100g,
        GrasaPor100g = a.GrasaPor100g,
        FibraPor100g = a.FibraPor100g,
        GramosPorUnidad = a.GramosPorUnidad,
        NombreUnidad = a.NombreUnidad,
        EsPersonalizado = a.EsPersonalizado
    };
}

public sealed record BuscarAlimentosConsulta(string? Buscar, string? Categoria, int Limite = 50) : IRequest<Result<IReadOnlyList<AlimentoDto>>>;

public sealed class BuscarAlimentosValidador : AbstractValidator<BuscarAlimentosConsulta>
{
    public BuscarAlimentosValidador()
    {
        RuleFor(x => x.Buscar).MaximumLength(100);
        RuleFor(x => x.Categoria).MaximumLength(60);
        RuleFor(x => x.Limite).InclusiveBetween(1, 200);
    }
}

public sealed class BuscarAlimentosHandler(ILectura lectura) : IRequestHandler<BuscarAlimentosConsulta, Result<IReadOnlyList<AlimentoDto>>>
{
    public async Task<Result<IReadOnlyList<AlimentoDto>>> Handle(BuscarAlimentosConsulta request, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT {AlimentoDto.Columnas}
            FROM `Alimentos`
            WHERE (@Buscar IS NULL OR `Nombre` LIKE @Buscar)
              AND (@Categoria IS NULL OR `Categoria` = @Categoria)
            ORDER BY `Nombre`
            LIMIT @Limite
            """;
        var parametros = new
        {
            Buscar = string.IsNullOrWhiteSpace(request.Buscar) ? null : $"%{request.Buscar.Trim()}%",
            Categoria = string.IsNullOrWhiteSpace(request.Categoria) ? null : request.Categoria.Trim(),
            request.Limite
        };
        return Result.Exito(await lectura.ListarAsync<AlimentoDto>(sql, parametros, cancellationToken));
    }
}

public sealed record ObtenerAlimentoConsulta(Guid Id) : IRequest<Result<AlimentoDto>>;

public sealed class ObtenerAlimentoHandler(ILectura lectura) : IRequestHandler<ObtenerAlimentoConsulta, Result<AlimentoDto>>
{
    public async Task<Result<AlimentoDto>> Handle(ObtenerAlimentoConsulta request, CancellationToken cancellationToken)
    {
        var alimento = await lectura.PrimeroAsync<AlimentoDto>(
            $"SELECT {AlimentoDto.Columnas} FROM `Alimentos` WHERE `Id` = @Id", new { request.Id }, cancellationToken);
        return alimento is null
            ? Error.NoEncontrado(CodigosError.AlimentoNoEncontrado, "No existe ese alimento.")
            : alimento;
    }
}

public sealed record CrearAlimentoComando(
    string Nombre,
    string Categoria,
    decimal KcalPor100g,
    decimal ProteinaPor100g,
    decimal CarbohidratosPor100g,
    decimal GrasaPor100g,
    decimal? FibraPor100g,
    decimal? GramosPorUnidad,
    string? NombreUnidad) : IRequest<Result<AlimentoDto>>;

public sealed class CrearAlimentoValidador : AbstractValidator<CrearAlimentoComando>
{
    public CrearAlimentoValidador()
    {
        RuleFor(x => x.Nombre).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Categoria).NotEmpty().MaximumLength(60);
        RuleFor(x => x.KcalPor100g).InclusiveBetween(0m, 900m);
        RuleFor(x => x.ProteinaPor100g).InclusiveBetween(0m, 100m);
        RuleFor(x => x.CarbohidratosPor100g).InclusiveBetween(0m, 100m);
        RuleFor(x => x.GrasaPor100g).InclusiveBetween(0m, 100m);
        RuleFor(x => x.FibraPor100g).InclusiveBetween(0m, 100m).When(x => x.FibraPor100g is not null);
        RuleFor(x => x.GramosPorUnidad).InclusiveBetween(1m, 2000m).When(x => x.GramosPorUnidad is not null);
        RuleFor(x => x.NombreUnidad).MaximumLength(40);
        RuleFor(x => x).Must(x => x.ProteinaPor100g + x.CarbohidratosPor100g + x.GrasaPor100g <= 100m)
            .WithName("proteinaPor100g").WithMessage("Los macros no pueden sumar más de 100 g cada 100 g.");
    }
}

public sealed class CrearAlimentoHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<CrearAlimentoComando, Result<AlimentoDto>>
{
    public async Task<Result<AlimentoDto>> Handle(CrearAlimentoComando request, CancellationToken cancellationToken)
    {
        var nombre = request.Nombre.Trim();
        if (await db.Alimentos.AnyAsync(a => a.Nombre == nombre, cancellationToken))
        {
            return Error.Conflicto(CodigosError.AlimentoDuplicado, $"Ya existe un alimento llamado {nombre}.");
        }

        var alimento = Alimento.Crear(new DatosAlimento(
            nombre, request.Categoria, request.KcalPor100g, request.ProteinaPor100g, request.CarbohidratosPor100g,
            request.GrasaPor100g, request.FibraPor100g, request.GramosPorUnidad, request.NombreUnidad), esPersonalizado: true, usuario.Id);
        db.Alimentos.Add(alimento);
        await db.SaveChangesAsync(cancellationToken);
        return AlimentoDto.Desde(alimento);
    }
}
