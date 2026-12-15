using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Funcionalidades.Perfil;

public sealed record ObtenerPerfilConsulta : IRequest<Result<PerfilDto>>;

public sealed class ObtenerPerfilHandler(ILectura lectura) : IRequestHandler<ObtenerPerfilConsulta, Result<PerfilDto>>
{
    public async Task<Result<PerfilDto>> Handle(ObtenerPerfilConsulta request, CancellationToken cancellationToken)
    {
        var fila = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, null, cancellationToken);
        return fila is null
            ? Error.NoEncontrado(CodigosError.PerfilNoEncontrado, "Todavía no hay perfil.")
            : fila.ADto();
    }
}
