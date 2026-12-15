using Formio.Domain.Comunes;

namespace Formio.Api.Modelos;

public sealed record ApiErrorDetalle(string Campo, string Mensaje);

public sealed record ApiError(string Code, string Message, IReadOnlyList<ApiErrorDetalle> Details)
{
    public static ApiError Desde(Error error) =>
        new(error.Codigo, error.Mensaje, error.Detalles.Select(d => new ApiErrorDetalle(d.Campo, d.Mensaje)).ToList());
}

public sealed record ApiResponse<T>(bool Success, T? Data, ApiError? Error, string TraceId)
{
    public static ApiResponse<T> Exitosa(T? datos, string traceId) => new(true, datos, null, traceId);
}

public static class ApiResponse
{
    public static ApiResponse<object> Exitosa(string traceId) => new(true, null, null, traceId);

    public static ApiResponse<object> Fallida(ApiError error, string traceId) => new(false, null, error, traceId);
}
