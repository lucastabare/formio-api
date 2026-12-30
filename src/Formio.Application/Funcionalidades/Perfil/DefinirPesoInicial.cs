using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Funcionalidades.Perfil;

/// <summary>Peso de partida manual. <c>PesoKg</c> null = volver a tomar el primer pesaje.</summary>
public sealed record DefinirPesoInicialComando(decimal? PesoKg, DateOnly? Fecha) : IRequest<Result<PerfilDto>>;

public sealed class DefinirPesoInicialValidador : AbstractValidator<DefinirPesoInicialComando>
{
    public DefinirPesoInicialValidador(IReloj reloj)
    {
        RuleFor(x => x.PesoKg).InclusiveBetween(30m, 300m).When(x => x.PesoKg is not null);
        RuleFor(x => x.Fecha)
            .Must(f => f is null || f.Value <= reloj.Hoy)
            .WithMessage("La fecha del peso inicial no puede ser futura.");
    }
}

public sealed class DefinirPesoInicialHandler(IFormioDbContext db, IReloj reloj, ISender mediador, IUsuarioActual usuario)
    : IRequestHandler<DefinirPesoInicialComando, Result<PerfilDto>>
{
    public async Task<Result<PerfilDto>> Handle(DefinirPesoInicialComando request, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(usuario.Id, cancellationToken);
        if (perfil is null)
        {
            return Error.NoEncontrado(CodigosError.PerfilNoEncontrado, "Todavía no hay perfil.");
        }

        perfil.DefinirPesoInicial(request.PesoKg, request.PesoKg is null ? null : request.Fecha ?? reloj.Hoy);
        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerPerfilConsulta(), cancellationToken);
    }
}
