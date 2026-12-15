using System.Data;
using Dapper;
using Formio.Application.Comunes.Interfaces;
using MySqlConnector;

namespace Formio.Infrastructure.Persistencia;

public sealed class Lectura(CadenaConexion cadena) : ILectura
{
    static Lectura() => ManejadoresDapper.Registrar();

    public async Task<IReadOnlyList<T>> ListarAsync<T>(string sql, object? parametros = null, CancellationToken ct = default)
    {
        await using var conexion = new MySqlConnection(cadena.Valor);
        var filas = await conexion.QueryAsync<T>(new CommandDefinition(sql, parametros, cancellationToken: ct));
        return filas.AsList();
    }

    public async Task<T?> PrimeroAsync<T>(string sql, object? parametros = null, CancellationToken ct = default)
    {
        await using var conexion = new MySqlConnection(cadena.Valor);
        return await conexion.QueryFirstOrDefaultAsync<T>(new CommandDefinition(sql, parametros, cancellationToken: ct));
    }

    public async Task<T> EscalarAsync<T>(string sql, object? parametros = null, CancellationToken ct = default)
    {
        await using var conexion = new MySqlConnection(cadena.Valor);
        return (await conexion.ExecuteScalarAsync<T>(new CommandDefinition(sql, parametros, cancellationToken: ct)))!;
    }
}

public sealed record CadenaConexion(string Valor);

public static class ManejadoresDapper
{
    private static int _registrado;

    public static void Registrar()
    {
        if (Interlocked.Exchange(ref _registrado, 1) == 1)
        {
            return;
        }

        SqlMapper.AddTypeHandler(new ManejadorDateOnly());
        SqlMapper.AddTypeHandler(new ManejadorTimeOnly());
    }

    private sealed class ManejadorDateOnly : SqlMapper.TypeHandler<DateOnly>
    {
        public override DateOnly Parse(object value) => value switch
        {
            DateOnly fecha => fecha,
            DateTime fechaHora => DateOnly.FromDateTime(fechaHora),
            _ => DateOnly.Parse(value.ToString()!, System.Globalization.CultureInfo.InvariantCulture)
        };

        public override void SetValue(IDbDataParameter parameter, DateOnly value)
        {
            parameter.DbType = DbType.Date;
            parameter.Value = value.ToDateTime(TimeOnly.MinValue);
        }
    }

    private sealed class ManejadorTimeOnly : SqlMapper.TypeHandler<TimeOnly>
    {
        public override TimeOnly Parse(object value) => value switch
        {
            TimeOnly hora => hora,
            TimeSpan lapso => TimeOnly.FromTimeSpan(lapso),
            DateTime fechaHora => TimeOnly.FromDateTime(fechaHora),
            _ => TimeOnly.Parse(value.ToString()!, System.Globalization.CultureInfo.InvariantCulture)
        };

        public override void SetValue(IDbDataParameter parameter, TimeOnly value)
        {
            parameter.DbType = DbType.Time;
            parameter.Value = value.ToTimeSpan();
        }
    }
}
