using Formio.Domain.Comunes;

namespace Formio.Domain.Entidades;

public sealed class RefreshToken : Entidad
{
    private RefreshToken()
    {
    }

    public Guid UsuarioId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTime FechaExpiracion { get; private set; }

    public DateTime? FechaRevocacion { get; private set; }

    public Guid? ReemplazadoPorId { get; private set; }

    public DateTime FechaCreacion { get; private set; }

    public static RefreshToken Crear(Guid usuarioId, string tokenHash, DateTime ahoraUtc, TimeSpan vigencia) => new()
    {
        UsuarioId = usuarioId,
        TokenHash = tokenHash,
        FechaCreacion = ahoraUtc,
        FechaExpiracion = ahoraUtc.Add(vigencia)
    };

    public bool EstaRevocado => FechaRevocacion is not null;

    public bool EstaActivo(DateTime ahoraUtc) => !EstaRevocado && FechaExpiracion > ahoraUtc;

    public void Revocar(DateTime ahoraUtc, Guid? reemplazadoPorId = null)
    {
        if (EstaRevocado)
        {
            return;
        }

        FechaRevocacion = ahoraUtc;
        ReemplazadoPorId = reemplazadoPorId;
    }
}
