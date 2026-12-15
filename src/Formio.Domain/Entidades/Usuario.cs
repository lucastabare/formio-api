using Formio.Domain.Comunes;

namespace Formio.Domain.Entidades;

public sealed class Usuario : Entidad
{
    private Usuario()
    {
    }

    public string Email { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public DateTime FechaCreacion { get; private set; }

    public DateTime? FechaUltimoLogin { get; private set; }

    public static Usuario Crear(string email, string passwordHash, DateTime ahoraUtc) => new()
    {
        Email = Normalizar(email),
        PasswordHash = passwordHash,
        FechaCreacion = ahoraUtc
    };

    public void ActualizarEmail(string email) => Email = Normalizar(email);

    public void ActualizarPassword(string passwordHash) => PasswordHash = passwordHash;

    public void RegistrarLogin(DateTime ahoraUtc) => FechaUltimoLogin = ahoraUtc;

    public static string Normalizar(string email) => email.Trim().ToLowerInvariant();
}
