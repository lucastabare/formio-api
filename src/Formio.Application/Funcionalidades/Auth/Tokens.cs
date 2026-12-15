using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;

namespace Formio.Application.Funcionalidades.Auth;

public sealed record TokensDto(string AccessToken, DateTime AccessTokenExpira, string RefreshToken, DateTime RefreshTokenExpira);

internal static class EmisorTokens
{
    public static (TokensDto Tokens, RefreshToken Registro) Emitir(Usuario usuario, IGeneradorTokens generador, DateTime ahoraUtc)
    {
        var acceso = generador.GenerarAcceso(usuario);
        var refresh = generador.GenerarRefresh();
        var registro = RefreshToken.Crear(usuario.Id, generador.Hashear(refresh), ahoraUtc, generador.VigenciaRefresh);
        return (new TokensDto(acceso.Token, acceso.Expira, refresh, registro.FechaExpiracion), registro);
    }
}
