using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;

namespace Formio.Db;

public sealed record ArchivoSql(string Carpeta, string Archivo, string Contenido, string Hash)
{
    public string Identificador => $"{Carpeta}/{Archivo}";
}

public sealed record Opciones(string? Conexion, string? Directorio, bool DryRun, bool Forzar, bool SinPostDeploy, string? Error)
{
    public const string VariableConexion = "DB_CONNECTION_STRING";

    public static Opciones Parsear(string[] args)
    {
        string? conexion = null, directorio = null;
        bool dryRun = false, forzar = false, sinPostDeploy = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--connection" when i + 1 < args.Length:
                    conexion = args[++i];
                    break;
                case "--dir" when i + 1 < args.Length:
                    directorio = args[++i];
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--forzar":
                    forzar = true;
                    break;
                case "--sin-postdeploy":
                    sinPostDeploy = true;
                    break;
                default:
                    return new Opciones(null, null, false, false, false, $"Argumento desconocido: {args[i]}");
            }
        }

        conexion ??= Environment.GetEnvironmentVariable(VariableConexion);
        if (!dryRun && string.IsNullOrWhiteSpace(conexion))
        {
            return new Opciones(null, null, false, false, false, $"Falta --connection o la variable {VariableConexion}.");
        }

        return new Opciones(conexion, directorio, dryRun, forzar, sinPostDeploy, null);
    }
}

public static class Planificador
{
    private sealed record Manifiesto(List<string> Carpetas, Dictionary<string, List<string>> Orden);

    public static IReadOnlyList<ArchivoSql> Planificar(string directorio, bool sinPostDeploy)
    {
        var manifiesto = JsonSerializer.Deserialize<Manifiesto>(
            File.ReadAllText(Path.Combine(directorio, "manifest.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("manifest.json vacío.");

        var plan = new List<ArchivoSql>();
        foreach (var carpeta in manifiesto.Carpetas)
        {
            if (sinPostDeploy && carpeta == "PostDeploy")
            {
                continue;
            }

            var ruta = Path.Combine(directorio, carpeta);
            var enDisco = Directory.Exists(ruta)
                ? Directory.GetFiles(ruta, "*.sql").Select(Path.GetFileNameWithoutExtension).Select(n => n!).ToHashSet(StringComparer.Ordinal)
                : [];
            var orden = manifiesto.Orden.GetValueOrDefault(carpeta)
                ?? throw new InvalidOperationException($"El manifiesto no declara orden para {carpeta}.");

            var huerfanos = enDisco.Except(orden).ToList();
            if (huerfanos.Count > 0)
            {
                throw new InvalidOperationException($"Archivos no declarados en manifest.json para {carpeta}: {string.Join(", ", huerfanos)}");
            }

            var faltantes = orden.Except(enDisco).ToList();
            if (faltantes.Count > 0)
            {
                throw new InvalidOperationException($"manifest.json declara archivos que no existen en {carpeta}: {string.Join(", ", faltantes)}");
            }

            foreach (var nombre in orden)
            {
                var contenido = File.ReadAllText(Path.Combine(ruta, nombre + ".sql"), Encoding.UTF8).Replace("\r\n", "\n");
                plan.Add(new ArchivoSql(carpeta, nombre + ".sql", contenido,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contenido)))));
            }
        }

        return plan;
    }
}

public static class Separador
{
    public static IReadOnlyList<string> Sentencias(string script)
    {
        var sentencias = new List<string>();
        var buffer = new StringBuilder();
        foreach (var linea in script.Split('\n'))
        {
            var recortada = linea.TrimEnd();
            if (buffer.Length == 0 && recortada.TrimStart().StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            if (recortada.EndsWith(';'))
            {
                buffer.AppendLine(recortada[..^1]);
                Volcar(sentencias, buffer);
                continue;
            }

            buffer.AppendLine(recortada);
        }

        Volcar(sentencias, buffer);
        return sentencias;
    }

    private static void Volcar(List<string> destino, StringBuilder buffer)
    {
        var texto = buffer.ToString().Trim();
        buffer.Clear();
        if (texto.Length > 0)
        {
            destino.Add(texto);
        }
    }
}

public static class Historial
{
    public static async Task AsegurarTablaAsync(MySqlConnection conexion)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS `__HistorialEsquema` (
                `Id` CHAR(36) NOT NULL,
                `Carpeta` VARCHAR(64) NOT NULL,
                `Archivo` VARCHAR(256) NOT NULL,
                `Hash` CHAR(64) NOT NULL,
                `FechaAplicacion` DATETIME(6) NOT NULL,
                `DuracionMs` INT NOT NULL,
                `Exito` TINYINT(1) NOT NULL,
                `Error` TEXT NULL,
                PRIMARY KEY (`Id`),
                KEY `IX___HistorialEsquema_Archivo` (`Carpeta`, `Archivo`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci
            """;
        await using var comando = new MySqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    public static async Task<HashSet<string>> AplicadosAsync(MySqlConnection conexion)
    {
        var aplicados = new HashSet<string>(StringComparer.Ordinal);
        await using var comando = new MySqlCommand("SELECT `Carpeta`, `Archivo`, `Hash` FROM `__HistorialEsquema` WHERE `Exito` = 1", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            aplicados.Add($"{lector.GetString(0)}/{lector.GetString(1)}|{lector.GetString(2)}");
        }

        return aplicados;
    }

    public static async Task RegistrarAsync(MySqlConnection conexion, ArchivoSql archivo, int duracionMs, string? error)
    {
        const string sql = """
            INSERT INTO `__HistorialEsquema` (`Id`, `Carpeta`, `Archivo`, `Hash`, `FechaAplicacion`, `DuracionMs`, `Exito`, `Error`)
            VALUES (@Id, @Carpeta, @Archivo, @Hash, @Fecha, @Duracion, @Exito, @Error)
            """;
        await using var comando = new MySqlCommand(sql, conexion);
        comando.Parameters.AddWithValue("@Id", Guid.NewGuid().ToString());
        comando.Parameters.AddWithValue("@Carpeta", archivo.Carpeta);
        comando.Parameters.AddWithValue("@Archivo", archivo.Archivo);
        comando.Parameters.AddWithValue("@Hash", archivo.Hash);
        comando.Parameters.AddWithValue("@Fecha", DateTime.UtcNow);
        comando.Parameters.AddWithValue("@Duracion", duracionMs);
        comando.Parameters.AddWithValue("@Exito", error is null ? 1 : 0);
        comando.Parameters.AddWithValue("@Error", (object?)error ?? DBNull.Value);
        await comando.ExecuteNonQueryAsync();
    }
}
