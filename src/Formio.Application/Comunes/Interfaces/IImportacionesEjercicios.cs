namespace Formio.Application.Comunes.Interfaces;

public enum EstadoImportacion
{
    Encolada,
    Procesando,
    Terminada,
    Fallida,
    Eliminada,
    Desconocida
}

/// <summary>Avance que el importador va guardando mientras corre (cada lote y en cada pausa por el rate limit de la IA).</summary>
public sealed record ProgresoImportacion(
    string Etapa,
    int Total,
    int Procesados,
    int Nuevos,
    int Actualizados,
    int ImagenesSubidas,
    int Traducidos,
    int SinTraducir,
    int Errores,
    DateTime ActualizadoUtc);

public sealed record InfoImportacion(
    string JobId,
    EstadoImportacion Estado,
    DateTime? CreadaUtc,
    DateTime? InicioUtc,
    DateTime? FinUtc,
    ProgresoImportacion? Progreso,
    string? Error)
{
    public bool EnCurso => Estado is EstadoImportacion.Encolada or EstadoImportacion.Procesando;
}

/// <summary>Importaciones del catálogo de ejercicios como jobs en segundo plano (Hangfire).</summary>
public interface IImportacionesEjercicios
{
    /// <summary>Encola una importación nueva y la recuerda como la última. Devuelve el id del job.</summary>
    string Encolar();

    string? UltimoJobId();

    InfoImportacion? Obtener(string jobId);

    void Reportar(string jobId, ProgresoImportacion progreso);
}
