using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.IdentityModel.Tokens;

namespace Formio.Infrastructure.Seguridad;

public sealed class HasherBcrypt : IHasherPassword
{
    public const int Factor = 12;

    public string Hashear(string password) => BCrypt.Net.BCrypt.HashPassword(password, Factor);

    public bool Verificar(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}

public sealed class OpcionesJwt
{
    public const string Seccion = "Jwt";
    public const string Emisor = "formio-api";
    public const string Audiencia = "formio-app";

    public string Secreto { get; set; } = string.Empty;

    public int MinutosAccess { get; set; } = 60;

    public int DiasRefresh { get; set; } = 30;

    public SymmetricSecurityKey Clave() => new(Encoding.UTF8.GetBytes(Secreto));
}

public static class ClaimsFormio
{
    public const string Rol = "rol";
    public const string DebeCambiarPassword = "dcp";

    public static string NombreRol(RolUsuario rol) => rol switch
    {
        RolUsuario.Admin => "admin",
        RolUsuario.Profe => "profe",
        _ => "alumno"
    };
}

public sealed class GeneradorTokensJwt(OpcionesJwt opciones, IReloj reloj) : IGeneradorTokens
{
    public TimeSpan VigenciaRefresh => TimeSpan.FromDays(opciones.DiasRefresh);

    public TokenAcceso GenerarAcceso(Usuario usuario)
    {
        var ahora = reloj.UtcAhora;
        var expira = ahora.AddMinutes(opciones.MinutosAccess);
        var token = new JwtSecurityToken(
            OpcionesJwt.Emisor,
            OpcionesJwt.Audiencia,
            [
                new Claim(JwtRegisteredClaimNames.Sub, usuario.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, usuario.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                new Claim(ClaimsFormio.DebeCambiarPassword, usuario.DebeCambiarPassword ? "true" : "false"),
                .. usuario.Roles.Select(r => r.Rol).Distinct().Order().Select(r => new Claim(ClaimsFormio.Rol, ClaimsFormio.NombreRol(r)))
            ],
            ahora,
            expira,
            new SigningCredentials(opciones.Clave(), SecurityAlgorithms.HmacSha256));

        return new TokenAcceso(new JwtSecurityTokenHandler().WriteToken(token), expira);
    }

    public string GenerarRefresh() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));

    public string Hashear(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken))).ToLowerInvariant();
}
