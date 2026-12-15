using Formio.Domain.Comunes;

namespace Formio.Api.Middlewares;

public sealed class ManejadorExcepcionesMiddleware(RequestDelegate siguiente, ILogger<ManejadorExcepcionesMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext contexto)
    {
        try
        {
            await siguiente(contexto);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            contexto.Response.StatusCode = 499;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error no controlado en {Metodo} {Ruta}", contexto.Request.Method, contexto.Request.Path);
            await EscritorErrores.EscribirAsync(contexto, StatusCodes.Status500InternalServerError, CodigosError.Interno,
                "Ocurrió un error inesperado.");
        }
    }
}
