using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Formio.Application.Funcionalidades.Comidas;

public sealed record EstimacionDto(string Origen, IReadOnlyList<ItemInput> Items);

public sealed record EstimarComidaComando(string Texto) : IRequest<Result<EstimacionDto>>;

public sealed class EstimarComidaValidador : AbstractValidator<EstimarComidaComando>
{
    public EstimarComidaValidador() => RuleFor(x => x.Texto).NotEmpty().MaximumLength(1000);
}

public sealed class EstimarComidaHandler(IFormioDbContext db, IClienteIa ia, ILogger<EstimarComidaHandler> logger, IUsuarioActual usuario)
    : IRequestHandler<EstimarComidaComando, Result<EstimacionDto>>
{
    public const string OrigenIa = "ia";
    public const string OrigenCatalogo = "catalogo";

    public async Task<Result<EstimacionDto>> Handle(EstimarComidaComando request, CancellationToken cancellationToken)
    {
        var catalogo = await db.Alimentos.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync(cancellationToken);

        if (ia.EstaConfigurado)
        {
            var noConsumidos = await db.AlimentosNoConsumidos.AsNoTracking().Where(a => a.UsuarioId == usuario.Id).OrderBy(a => a.Orden).ToListAsync(cancellationToken);
            var resultado = await ia.EstimarComidaAsync(
                request.Texto,
                noConsumidos.Select(a => new AlimentoNoConsumidoIa(a.Nombre, a.Excepciones)).ToList(),
                cancellationToken);

            if (resultado.EsExitoso)
            {
                var items = resultado.Value.Select(i => new ItemInput(
                    EstimadorLocal.Buscar(i.Descripcion, catalogo)?.Id,
                    i.Descripcion, i.Gramos, i.Kcal, i.ProteinaG, i.CarbohidratosG, i.GrasaG, OrigenItem.Ia)).ToList();
                return new EstimacionDto(OrigenIa, items);
            }

            logger.LogWarning("La IA no pudo estimar la comida, se usa el catálogo: {Error}", resultado.Error.Mensaje);
        }

        var locales = EstimadorLocal.Estimar(request.Texto, catalogo)
            .Select(e =>
            {
                var n = e.Alimento.Para(e.Gramos);
                return new ItemInput(e.Alimento.Id, e.Alimento.Nombre, e.Gramos, n.Kcal, n.ProteinaG, n.CarbohidratosG, n.GrasaG, OrigenItem.Catalogo);
            })
            .ToList();
        return new EstimacionDto(OrigenCatalogo, locales);
    }
}
