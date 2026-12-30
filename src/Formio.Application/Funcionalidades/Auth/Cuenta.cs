using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Auth;

public sealed record SesionDto(UsuarioSesionDto Usuario, IReadOnlyList<RolUsuario> Roles, bool DebeCambiarPassword);

public sealed record ObtenerYoConsulta : IRequest<Result<SesionDto>>;

public sealed class ObtenerYoHandler(IFormioDbContext db, IUsuarioActual actual) : IRequestHandler<ObtenerYoConsulta, Result<SesionDto>>
{
    public async Task<Result<SesionDto>> Handle(ObtenerYoConsulta request, CancellationToken cancellationToken)
    {
        var usuario = await db.Usuarios.AsNoTracking().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == actual.Id, cancellationToken);
        return usuario is null
            ? Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe el usuario.")
            : new SesionDto(UsuarioSesionDto.De(usuario), usuario.Roles.Select(r => r.Rol).Order().ToList(), usuario.DebeCambiarPassword);
    }
}

public sealed record ActualizarYoComando(string Nombre, string Apellido, string? Telefono) : IRequest<Result<SesionDto>>;

public sealed class ActualizarYoValidador : AbstractValidator<ActualizarYoComando>
{
    public ActualizarYoValidador()
    {
        RuleFor(x => x.Nombre).NombrePersona();
        RuleFor(x => x.Apellido).NombrePersona();
        RuleFor(x => x.Telefono).Telefono();
    }
}

public sealed class ActualizarYoHandler(IFormioDbContext db, IUsuarioActual actual, ISender mediador)
    : IRequestHandler<ActualizarYoComando, Result<SesionDto>>
{
    public async Task<Result<SesionDto>> Handle(ActualizarYoComando request, CancellationToken cancellationToken)
    {
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == actual.Id, cancellationToken);
        if (usuario is null)
        {
            return Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe el usuario.");
        }

        usuario.ActualizarDatos(request.Nombre, request.Apellido, request.Telefono);
        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerYoConsulta(), cancellationToken);
    }
}

public sealed record CambiarPasswordComando(string PasswordActual, string PasswordNueva) : IRequest<Result<TokensDto>>;

public sealed class CambiarPasswordValidador : AbstractValidator<CambiarPasswordComando>
{
    public CambiarPasswordValidador()
    {
        RuleFor(x => x.PasswordActual).NotEmpty().WithMessage("Ingresá tu contraseña actual.").MaximumLength(256);
        RuleFor(x => x.PasswordNueva).PasswordValida();
        RuleFor(x => x.PasswordNueva).NotEqual(x => x.PasswordActual)
            .WithMessage("La contraseña nueva tiene que ser distinta de la actual.");
    }
}

/// <summary>
/// Cambia la contraseña del usuario logueado (también la temporal). Revoca todas sus sesiones y devuelve un par de
/// tokens nuevo, ya sin <c>debeCambiarPassword</c>.
/// </summary>
public sealed class CambiarPasswordHandler(
    IFormioDbContext db,
    IUsuarioActual actual,
    IHasherPassword hasher,
    IGeneradorTokens generador,
    IReloj reloj,
    CacheEstadoUsuarios estados) : IRequestHandler<CambiarPasswordComando, Result<TokensDto>>
{
    public async Task<Result<TokensDto>> Handle(CambiarPasswordComando request, CancellationToken cancellationToken)
    {
        var usuario = await db.Usuarios.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == actual.Id, cancellationToken);
        if (usuario is null)
        {
            return Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe el usuario.");
        }

        if (!hasher.Verificar(request.PasswordActual, usuario.PasswordHash))
        {
            return Error.Validacion(CodigosError.PasswordIncorrecta, "La contraseña actual no es correcta.",
                [new DetalleError("passwordActual", "La contraseña actual no es correcta.")]);
        }

        var ahora = reloj.UtcAhora;
        usuario.ActualizarPassword(hasher.Hashear(request.PasswordNueva));
        var activos = await db.RefreshTokens.Where(t => t.UsuarioId == usuario.Id && t.FechaRevocacion == null).ToListAsync(cancellationToken);
        activos.ForEach(t => t.Revocar(ahora));

        var (tokens, registro) = EmisorTokens.Emitir(usuario, generador, ahora);
        db.RefreshTokens.Add(registro);
        await db.SaveChangesAsync(cancellationToken);
        estados.Invalidar(usuario.Id);
        return tokens;
    }
}
