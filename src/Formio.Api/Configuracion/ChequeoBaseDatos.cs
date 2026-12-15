using Formio.Infrastructure.Persistencia;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MySqlConnector;

namespace Formio.Api.Configuracion;

public sealed class ChequeoBaseDatos(CadenaConexion cadena) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var conexion = new MySqlConnection(cadena.Valor);
            await conexion.OpenAsync(cancellationToken);
            await using var comando = new MySqlCommand("SELECT 1", conexion);
            await comando.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("MySQL no responde.", ex);
        }
    }
}
