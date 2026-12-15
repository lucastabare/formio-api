using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Auth;

public sealed record LoginComando(string Email, string Password) : IRequest<Result<TokensDto>>;

public sealed class LoginValidador : AbstractValidator<LoginComando>
{
    public LoginValidador()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(256);
    }
}

public sealed class LoginHandler(
    IFormioDbContext db,
    IHasherPassword hasher,
    IGeneradorTokens generador,
    IReloj reloj) : IRequestHandler<LoginComando, Result<TokensDto>>
{
    private const string HashSenuelo = "$2a$12$C6UzMDM.H6dfI/f/IKcEeO5L0vC1cPZpF7r9g5RcQ0Z0hFqX7n5yK";

    public async Task<Result<TokensDto>> Handle(LoginComando request, CancellationToken cancellationToken)
    {
        var email = Usuario.Normalizar(request.Email);
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        var valida = hasher.Verificar(request.Password, usuario?.PasswordHash ?? HashSenuelo);
        if (usuario is null || !valida)
        {
            return Error.NoAutorizado(CodigosError.CredencialesInvalidas, "Email o contraseña incorrectos.");
        }

        usuario.RegistrarLogin(reloj.UtcAhora);
        var (tokens, registro) = EmisorTokens.Emitir(usuario, generador, reloj.UtcAhora);
        db.RefreshTokens.Add(registro);
        await db.SaveChangesAsync(cancellationToken);
        return tokens;
    }
}
