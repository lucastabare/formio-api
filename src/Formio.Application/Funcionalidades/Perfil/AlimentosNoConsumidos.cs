using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Perfil;

public sealed record AlimentoNoConsumidoDto(Guid Id, string Nombre, IReadOnlyList<string> Excepciones);

public sealed record AlimentoNoConsumidoInput(string Nombre, IReadOnlyList<string>? Excepciones);

public sealed record ObtenerAlimentosNoConsumidosConsulta : IRequest<Result<IReadOnlyList<AlimentoNoConsumidoDto>>>;

public sealed class AlimentoNoConsumidoFila
{
    public Guid Id { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? ExcepcionesTexto { get; init; }

    public AlimentoNoConsumidoDto ADto() => new(
        Id,
        Nombre,
        string.IsNullOrWhiteSpace(ExcepcionesTexto)
            ? []
            : ExcepcionesTexto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

public sealed class ObtenerAlimentosNoConsumidosHandler(ILectura lectura, IUsuarioActual usuario)
    : IRequestHandler<ObtenerAlimentosNoConsumidosConsulta, Result<IReadOnlyList<AlimentoNoConsumidoDto>>>
{
    public const string Sql =
        "SELECT `Id`, `Nombre`, `ExcepcionesTexto` FROM `AlimentosNoConsumidos` WHERE `UsuarioId` = @UsuarioId ORDER BY `Orden`, `Nombre`";

    public async Task<Result<IReadOnlyList<AlimentoNoConsumidoDto>>> Handle(
        ObtenerAlimentosNoConsumidosConsulta request, CancellationToken cancellationToken)
    {
        var filas = await lectura.ListarAsync<AlimentoNoConsumidoFila>(Sql, new { UsuarioId = usuario.Id }, cancellationToken);
        return Result.Exito<IReadOnlyList<AlimentoNoConsumidoDto>>(filas.Select(f => f.ADto()).ToList());
    }
}

public sealed record ReemplazarAlimentosNoConsumidosComando(IReadOnlyList<AlimentoNoConsumidoInput> Items)
    : IRequest<Result<IReadOnlyList<AlimentoNoConsumidoDto>>>;

public sealed class ReemplazarAlimentosNoConsumidosValidador : AbstractValidator<ReemplazarAlimentosNoConsumidosComando>
{
    public ReemplazarAlimentosNoConsumidosValidador()
    {
        RuleFor(x => x.Items).NotNull().Must(i => i.Count <= 100).WithMessage("Hasta 100 alimentos.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.Nombre).NotEmpty().MaximumLength(100);
            item.RuleForEach(i => i.Excepciones).NotEmpty().MaximumLength(60).Must(e => !e.Contains(','))
                .WithMessage("Una excepción no puede tener comas.");
        });
        RuleFor(x => x.Items)
            .Must(i => i.Select(a => a.Nombre.Trim().ToLowerInvariant()).Distinct().Count() == i.Count)
            .When(x => x.Items is not null && x.Items.All(i => i.Nombre is not null))
            .WithMessage("Hay alimentos repetidos.");
    }
}

public sealed class ReemplazarAlimentosNoConsumidosHandler(IFormioDbContext db, ISender mediador, IUsuarioActual usuario)
    : IRequestHandler<ReemplazarAlimentosNoConsumidosComando, Result<IReadOnlyList<AlimentoNoConsumidoDto>>>
{
    public async Task<Result<IReadOnlyList<AlimentoNoConsumidoDto>>> Handle(
        ReemplazarAlimentosNoConsumidosComando request, CancellationToken cancellationToken)
    {
        var actuales = await db.AlimentosNoConsumidos.Where(a => a.UsuarioId == usuario.Id).ToListAsync(cancellationToken);
        db.AlimentosNoConsumidos.RemoveRange(actuales);
        for (var i = 0; i < request.Items.Count; i++)
        {
            db.AlimentosNoConsumidos.Add(AlimentoNoConsumido.Crear(request.Items[i].Nombre, request.Items[i].Excepciones, i + 1));
        }

        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerAlimentosNoConsumidosConsulta(), cancellationToken);
    }
}
