using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Auth;

public sealed record LogoutComando(string RefreshToken) : IRequest<Result>;

public sealed class LogoutValidador : AbstractValidator<LogoutComando>
{
    public LogoutValidador() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
}

public sealed class LogoutHandler(IFormioDbContext db, IGeneradorTokens generador, IReloj reloj)
    : IRequestHandler<LogoutComando, Result>
{
    public async Task<Result> Handle(LogoutComando request, CancellationToken cancellationToken)
    {
        var hash = generador.Hashear(request.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (token is not null)
        {
            token.Revocar(reloj.UtcAhora);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Exito();
    }
}
