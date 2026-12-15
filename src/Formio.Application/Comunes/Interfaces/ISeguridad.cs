using Formio.Domain.Entidades;

namespace Formio.Application.Comunes.Interfaces;

public interface IHasherPassword
{
    string Hashear(string password);

    bool Verificar(string password, string hash);
}

public sealed record TokenAcceso(string Token, DateTime Expira);

public interface IGeneradorTokens
{
    TokenAcceso GenerarAcceso(Usuario usuario);

    string GenerarRefresh();

    string Hashear(string refreshToken);

    TimeSpan VigenciaRefresh { get; }
}
