using System.Text;
using Formio.Db;
using MySqlConnector;

Console.OutputEncoding = Encoding.UTF8;

var opciones = Opciones.Parsear(args);
if (opciones.Error is not null)
{
    Console.Error.WriteLine(opciones.Error);
    return 1;
}

var directorio = opciones.Directorio ?? AppContext.BaseDirectory;
IReadOnlyList<ArchivoSql> plan;
try
{
    plan = Planificador.Planificar(directorio, opciones.SinPostDeploy);
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

if (opciones.DryRun)
{
    Console.WriteLine($"Plan de ejecución ({plan.Count} archivos):");
    plan.ToList().ForEach(a => Console.WriteLine($"  {a.Identificador}"));
    return 0;
}

var cadena = new MySqlConnectionStringBuilder(opciones.Conexion!) { AllowUserVariables = true }.ConnectionString;
await using var conexion = new MySqlConnection(cadena);
try
{
    await conexion.OpenAsync();
}
catch (Exception ex)
{
    Console.Error.WriteLine($"No se pudo conectar a MySQL: {ex.Message}");
    return 1;
}

await Historial.AsegurarTablaAsync(conexion);
var aplicados = await Historial.AplicadosAsync(conexion);

foreach (var archivo in plan)
{
    if (!opciones.Forzar && aplicados.Contains($"{archivo.Identificador}|{archivo.Hash}"))
    {
        Console.WriteLine($"[SKIP] {archivo.Identificador}");
        continue;
    }

    var inicio = DateTime.UtcNow;
    try
    {
        foreach (var sentencia in Separador.Sentencias(archivo.Contenido))
        {
            await using var comando = new MySqlCommand(sentencia, conexion) { CommandTimeout = 300 };
            await comando.ExecuteNonQueryAsync();
        }

        await Historial.RegistrarAsync(conexion, archivo, (int)(DateTime.UtcNow - inicio).TotalMilliseconds, null);
        Console.WriteLine($"[OK] {archivo.Identificador}");
    }
    catch (Exception ex)
    {
        await Historial.RegistrarAsync(conexion, archivo, (int)(DateTime.UtcNow - inicio).TotalMilliseconds, ex.Message);
        Console.Error.WriteLine($"[ERROR] {archivo.Identificador}: {ex.Message}");
        return 1;
    }
}

Console.WriteLine($"Esquema aplicado ({plan.Count} archivos).");
return 0;
