using Formio.Application.Funcionalidades.Perfil;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/perfil")]
public sealed class PerfilController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Obtener(CancellationToken ct) => Enviar(new ObtenerPerfilConsulta(), ct);

    [HttpPut]
    public Task<IActionResult> Actualizar(ActualizarPerfilComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpGet("alimentos-no-consumidos")]
    public Task<IActionResult> AlimentosNoConsumidos(CancellationToken ct) => Enviar(new ObtenerAlimentosNoConsumidosConsulta(), ct);

    [HttpPut("alimentos-no-consumidos")]
    public Task<IActionResult> ReemplazarAlimentosNoConsumidos(ReemplazarAlimentosNoConsumidosComando comando, CancellationToken ct) =>
        Enviar(comando, ct);
}
