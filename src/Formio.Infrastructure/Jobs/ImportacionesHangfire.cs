using System.Text.Json;
using Formio.Application.Comunes.Interfaces;
using Hangfire;
using Hangfire.States;
using Hangfire.Storage;

namespace Formio.Infrastructure.Jobs;

/// <summary>
/// Importaciones de ejercicios sobre Hangfire: el estado es el del job y el progreso se guarda como parámetro del job
/// (persiste en MySQL junto al job). El id de la última importación queda en un hash de Hangfire.
/// </summary>
public sealed class ImportacionesHangfire(IBackgroundJobClient cola, JobStorage almacen) : IImportacionesEjercicios
{
    public const string Hash = "formio:importacion-ejercicios";
    public const string CampoUltimo = "ultimoJobId";
    public const string ParametroProgreso = "formio-progreso";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Encolar()
    {
        var jobId = cola.Enqueue<JobsFormio>(j => j.ImportarEjerciciosAsync(null, CancellationToken.None));
        using var conexion = almacen.GetConnection();
        conexion.SetRangeInHash(Hash, [new KeyValuePair<string, string>(CampoUltimo, jobId)]);
        return jobId;
    }

    public string? UltimoJobId()
    {
        using var conexion = almacen.GetConnection();
        return conexion.GetAllEntriesFromHash(Hash)?.GetValueOrDefault(CampoUltimo);
    }

    public InfoImportacion? Obtener(string jobId)
    {
        using var conexion = almacen.GetConnection();
        var datos = conexion.GetJobData(jobId);
        if (datos is null)
        {
            return null;
        }

        var estado = conexion.GetStateData(jobId);
        var historial = almacen.GetMonitoringApi().JobDetails(jobId)?.History ?? [];
        DateTime? Cuando(string nombre) => historial.Where(h => h.StateName == nombre).Select(h => (DateTime?)h.CreatedAt).Max();

        var progreso = conexion.GetJobParameter(jobId, ParametroProgreso) is { Length: > 0 } json
            ? JsonSerializer.Deserialize<ProgresoImportacion>(json, Json)
            : null;
        var nombre = estado?.Name ?? datos.State;
        string? error = null;
        if (nombre == FailedState.StateName && estado?.Data is { } d && d.TryGetValue("ExceptionMessage", out var mensaje))
        {
            error = mensaje;
        }

        return new InfoImportacion(
            jobId,
            Mapear(nombre),
            DateTime.SpecifyKind(datos.CreatedAt, DateTimeKind.Utc),
            Utc(Cuando(ProcessingState.StateName)),
            Utc(Cuando(SucceededState.StateName) ?? Cuando(FailedState.StateName) ?? Cuando(DeletedState.StateName)),
            progreso,
            error);
    }

    public void Reportar(string jobId, ProgresoImportacion progreso)
    {
        using var conexion = almacen.GetConnection();
        conexion.SetJobParameter(jobId, ParametroProgreso, JsonSerializer.Serialize(progreso, Json));
    }

    public static EstadoImportacion Mapear(string? estado)
    {
        if (estado == EnqueuedState.StateName || estado == ScheduledState.StateName || estado == AwaitingState.StateName)
        {
            return EstadoImportacion.Encolada;
        }

        if (estado == ProcessingState.StateName)
        {
            return EstadoImportacion.Procesando;
        }

        if (estado == SucceededState.StateName)
        {
            return EstadoImportacion.Terminada;
        }

        if (estado == FailedState.StateName)
        {
            return EstadoImportacion.Fallida;
        }

        return estado == DeletedState.StateName ? EstadoImportacion.Eliminada : EstadoImportacion.Desconocida;
    }

    private static DateTime? Utc(DateTime? fecha) => fecha is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : null;
}
