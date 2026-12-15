using Microsoft.Extensions.Configuration;

namespace Formio.Infrastructure.Configuracion;

public static class Secretos
{
    public const string DbConnectionString = "DB_CONNECTION_STRING";
    public const string ApiKey = "FORMIO_API_KEY";
    public const string JwtSecret = "JWT_SECRET";
    public const string OwnerEmail = "OWNER_EMAIL";
    public const string OwnerPassword = "OWNER_PASSWORD";
    public const string MinioEndpoint = "MINIO_ENDPOINT";
    public const string MinioAccessKey = "MINIO_ACCESS_KEY";
    public const string MinioSecretKey = "MINIO_SECRET_KEY";
    public const string IaUrl = "TALLERYA_IA_URL";
    public const string IaApiKey = "TALLERYA_IA_API_KEY";

    public const int LargoMinimoJwt = 32;
    public const int LargoMinimoPassword = 10;

    public static string? Leer(IConfiguration configuracion, string clave)
    {
        var valor = configuracion[clave];
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    public static IReadOnlyList<string> Faltantes(IConfiguration configuracion)
    {
        var problemas = new List<string>();
        foreach (var clave in new[] { DbConnectionString, ApiKey, JwtSecret, OwnerEmail, OwnerPassword })
        {
            if (Leer(configuracion, clave) is null)
            {
                problemas.Add($"{clave} no está definida");
            }
        }

        if (Leer(configuracion, JwtSecret) is { Length: < LargoMinimoJwt })
        {
            problemas.Add($"{JwtSecret} tiene que tener al menos {LargoMinimoJwt} caracteres");
        }

        if (Leer(configuracion, OwnerPassword) is { Length: < LargoMinimoPassword })
        {
            problemas.Add($"{OwnerPassword} tiene que tener al menos {LargoMinimoPassword} caracteres");
        }

        var minio = new[] { MinioEndpoint, MinioAccessKey, MinioSecretKey }.Select(c => Leer(configuracion, c) is not null).ToList();
        if (minio.Any(c => c) && !minio.All(c => c))
        {
            problemas.Add($"MinIO a medias: definí {MinioEndpoint}, {MinioAccessKey} y {MinioSecretKey} juntas o ninguna");
        }

        if ((Leer(configuracion, IaUrl) is null) != (Leer(configuracion, IaApiKey) is null))
        {
            problemas.Add($"IA a medias: definí {IaUrl} y {IaApiKey} juntas o ninguna");
        }

        return problemas;
    }
}
