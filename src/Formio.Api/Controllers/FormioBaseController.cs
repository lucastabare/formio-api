using Formio.Api.Modelos;
using Formio.Domain.Comunes;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class FormioBaseController(ISender mediador) : ControllerBase
{
    protected ISender Mediador { get; } = mediador;

    protected async Task<IActionResult> Enviar<T>(IRequest<Result<T>> solicitud, CancellationToken ct, int estadoExito = StatusCodes.Status200OK)
    {
        var resultado = await Mediador.Send(solicitud, ct);
        return resultado.EsExitoso
            ? StatusCode(estadoExito, ApiResponse<T>.Exitosa(resultado.Value, HttpContext.TraceIdentifier))
            : Fallo(resultado.Error);
    }

    protected IActionResult Responder<T>(Result<T> resultado, int estadoExito = StatusCodes.Status200OK) =>
        resultado.EsExitoso
            ? StatusCode(estadoExito, ApiResponse<T>.Exitosa(resultado.Value, HttpContext.TraceIdentifier))
            : Fallo(resultado.Error);

    protected async Task<IActionResult> Enviar(IRequest<Result> solicitud, CancellationToken ct)
    {
        var resultado = await Mediador.Send(solicitud, ct);
        return resultado.EsExitoso ? Ok(ApiResponse.Exitosa(HttpContext.TraceIdentifier)) : Fallo(resultado.Error);
    }

    private ObjectResult Fallo(Error error) =>
        StatusCode(MapearEstado(error.Tipo), ApiResponse.Fallida(ApiError.Desde(error), HttpContext.TraceIdentifier));

    public static int MapearEstado(TipoError tipo) => tipo switch
    {
        TipoError.Validacion => StatusCodes.Status400BadRequest,
        TipoError.NoAutorizado => StatusCodes.Status401Unauthorized,
        TipoError.Prohibido => StatusCodes.Status403Forbidden,
        TipoError.NoEncontrado => StatusCodes.Status404NotFound,
        TipoError.Conflicto => StatusCodes.Status409Conflict,
        TipoError.NoDisponible => StatusCodes.Status503ServiceUnavailable,
        TipoError.DemasiadasSolicitudes => StatusCodes.Status429TooManyRequests,
        _ => StatusCodes.Status500InternalServerError
    };
}
