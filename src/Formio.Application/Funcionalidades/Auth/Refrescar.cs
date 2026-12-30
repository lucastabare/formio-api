using FluentValidation;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Auth;

public sealed record RefrescarComando(string RefreshToken) : IRequest<Result<TokensDto>>;

public sealed class RefrescarValidador : AbstractValidator<RefrescarComando>
{
    public RefrescarValidador() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
}

public sealed class RefrescarHandler(
    IFormioDbContext db,
    IGeneradorTokens generador,
    IReloj reloj) : IRequestHandler<RefrescarComando, Result<TokensDto>>
{
    public async Task<Result<TokensDto>> Handle(RefrescarComando request, CancellationToken cancellationToken)
    {
        var ahora = reloj.UtcAhora;
        var hash = generador.Hashear(request.RefreshToken);
        var actual = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (actual is null)
        {
            return Error.NoAutorizado(CodigosError.RefreshInvalido, "La sesión no es válida. Iniciá sesión de nuevo.");
        }

        if (actual.EstaRevocado)
        {
            if (actual.ReemplazadoPorId is not null)
            {
                var activos = await db.RefreshTokens
                    .Where(t => t.UsuarioId == actual.UsuarioId && t.FechaRevocacion == null)
                    .ToListAsync(cancellationToken);
                activos.ForEach(t => t.Revocar(ahora));
                await db.SaveChangesAsync(cancellationToken);
                return Error.NoAutorizado(CodigosError.RefreshReutilizado, "La sesión se usó dos veces y se cerró por seguridad.");
            }

            return Error.NoAutorizado(CodigosError.RefreshInvalido, "La sesión fue cerrada. Iniciá sesión de nuevo.");
        }

        if (!actual.EstaActivo(ahora))
        {
            return Error.NoAutorizado(CodigosError.RefreshInvalido, "La sesión venció. Iniciá sesión de nuevo.");
        }

        var usuario = await db.Usuarios.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == actual.UsuarioId, cancellationToken);
        if (usuario is null)
        {
            return Error.NoAutorizado(CodigosError.RefreshInvalido, "La sesión no es válida. Iniciá sesión de nuevo.");
        }

        if (!usuario.Activo)
        {
            return Error.NoAutorizado(CodigosError.UsuarioDesactivado, "Tu usuario está desactivado. Hablá con tu profe.");
        }

        var (tokens, registro) = EmisorTokens.Emitir(usuario, generador, ahora);
        db.RefreshTokens.Add(registro);
        actual.Revocar(ahora, registro.Id);
        await db.SaveChangesAsync(cancellationToken);
        return tokens;
    }
}
