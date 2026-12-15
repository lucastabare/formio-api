namespace Formio.Application.Comunes.Interfaces;

public interface ILectura
{
    Task<IReadOnlyList<T>> ListarAsync<T>(string sql, object? parametros = null, CancellationToken ct = default);

    Task<T?> PrimeroAsync<T>(string sql, object? parametros = null, CancellationToken ct = default);

    Task<T> EscalarAsync<T>(string sql, object? parametros = null, CancellationToken ct = default);
}
