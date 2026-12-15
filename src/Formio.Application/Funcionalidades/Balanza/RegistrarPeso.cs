using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;

namespace Formio.Application.Funcionalidades.Balanza;

public sealed record PesajeDto(Guid Id, DateTime FechaHora, decimal PesoKg, string? Nota);

public sealed record RegistrarPesoComando(DateTime? FechaHora, decimal PesoKg, string? Nota) : IRequest<Result<PesajeDto>>;

public sealed class RegistrarPesoValidador : AbstractValidator<RegistrarPesoComando>
{
    public RegistrarPesoValidador(IReloj reloj)
    {
        RuleFor(x => x.PesoKg).InclusiveBetween(30m, 300m);
        RuleFor(x => x.Nota).MaximumLength(500);
        RuleFor(x => x.FechaHora)
            .Must(f => f is null || f.Value <= reloj.Ahora.AddMinutes(5))
            .WithMessage("La fecha y hora no puede ser futura.");
    }
}

public sealed class RegistrarPesoHandler(IFormioDbContext db, IReloj reloj)
    : IRequestHandler<RegistrarPesoComando, Result<PesajeDto>>
{
    public async Task<Result<PesajeDto>> Handle(RegistrarPesoComando request, CancellationToken cancellationToken)
    {
        var pesaje = Pesaje.Registrar(request.FechaHora ?? reloj.Ahora, request.PesoKg, request.Nota);
        db.Pesajes.Add(pesaje);
        await db.SaveChangesAsync(cancellationToken);
        return new PesajeDto(pesaje.Id, pesaje.FechaHora, pesaje.PesoKg, pesaje.Nota);
    }
}
