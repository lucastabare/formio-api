using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;

namespace Formio.Application.Funcionalidades.Auth;

public sealed record UsuarioSesionDto(Guid Id, string Nombre, string Apellido, string Email, string? Telefono)
{
    public static UsuarioSesionDto De(Usuario u) => new(u.Id, u.Nombre, u.Apellido, u.Email, u.Telefono);
}

public sealed record TokensDto(
    string AccessToken,
    DateTime AccessTokenExpira,
    string RefreshToken,
    DateTime RefreshTokenExpira,
    UsuarioSesionDto Usuario,
    IReadOnlyList<RolUsuario> Roles,
    bool DebeCambiarPassword);

internal static class EmisorTokens
{
    /// <summary>Par nuevo de tokens. El usuario tiene que venir con sus roles cargados.</summary>
    public static (TokensDto Tokens, RefreshToken Registro) Emitir(Usuario usuario, IGeneradorTokens generador, DateTime ahoraUtc)
    {
        var acceso = generador.GenerarAcceso(usuario);
        var refresh = generador.GenerarRefresh();
        var registro = RefreshToken.Crear(usuario.Id, generador.Hashear(refresh), ahoraUtc, generador.VigenciaRefresh);
        return (new TokensDto(
            acceso.Token,
            acceso.Expira,
            refresh,
            registro.FechaExpiracion,
            UsuarioSesionDto.De(usuario),
            usuario.Roles.Select(r => r.Rol).Order().ToList(),
            usuario.DebeCambiarPassword), registro);
    }
}
