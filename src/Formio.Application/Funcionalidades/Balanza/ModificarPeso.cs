using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Balanza;

/// <summary>Edita un pesaje. Sin <c>FechaHora</c> conserva la que tenía.</summary>
public sealed record ModificarPesoComando(Guid Id, DateTime? FechaHora, decimal PesoKg, string? Nota) : IRequest<Result<PesajeDto>>;

public sealed class ModificarPesoValidador : AbstractValidator<ModificarPesoComando>
{
    public ModificarPesoValidador(IReloj reloj)
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.PesoKg).InclusiveBetween(30m, 300m);
        RuleFor(x => x.Nota).MaximumLength(500);
        RuleFor(x => x.FechaHora)
            .Must(f => f is null || f.Value <= reloj.Ahora.AddMinutes(5))
            .WithMessage("La fecha y hora no puede ser futura.");
    }
}

public sealed class ModificarPesoHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<ModificarPesoComando, Result<PesajeDto>>
{
    public async Task<Result<PesajeDto>> Handle(ModificarPesoComando request, CancellationToken cancellationToken)
    {
        var pesaje = await db.Pesajes.FirstOrDefaultAsync(p => p.Id == request.Id && p.UsuarioId == usuario.Id, cancellationToken);
        if (pesaje is null)
        {
            return Error.NoEncontrado(CodigosError.PesajeNoEncontrado, "No existe ese pesaje.");
        }

        pesaje.Modificar(request.FechaHora ?? pesaje.FechaHora, request.PesoKg, request.Nota);
        await db.SaveChangesAsync(cancellationToken);
        return new PesajeDto(pesaje.Id, pesaje.FechaHora, pesaje.PesoKg, pesaje.Nota);
    }
}
