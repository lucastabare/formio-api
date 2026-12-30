using Formio.Api.Configuracion;
using Formio.Application.Funcionalidades.Perfil;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Formio.Api.Controllers;

[Route("api/perfil")]
[Authorize(Policy = Politicas.Alumno)]
public sealed class PerfilController(ISender mediador) : FormioBaseController(mediador)
{
    [HttpGet]
    public Task<IActionResult> Obtener(CancellationToken ct) => Enviar(new ObtenerPerfilConsulta(), ct);

    [HttpPut]
    public Task<IActionResult> Actualizar(ActualizarPerfilComando comando, CancellationToken ct) => Enviar(comando, ct);

    /// <summary>Peso de partida manual; <c>pesoKg: null</c> vuelve a tomar el primer pesaje.</summary>
    [HttpPut("peso-inicial")]
    public Task<IActionResult> DefinirPesoInicial(DefinirPesoInicialComando comando, CancellationToken ct) => Enviar(comando, ct);

    [HttpGet("alimentos-no-consumidos")]
    public Task<IActionResult> AlimentosNoConsumidos(CancellationToken ct) => Enviar(new ObtenerAlimentosNoConsumidosConsulta(), ct);

    [HttpPut("alimentos-no-consumidos")]
    public Task<IActionResult> ReemplazarAlimentosNoConsumidos(ReemplazarAlimentosNoConsumidosComando comando, CancellationToken ct) =>
        Enviar(comando, ct);
}
