using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Funcionalidades.Perfil;

public sealed record ObtenerPerfilConsulta : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<PerfilDto>>;

public sealed class ObtenerPerfilHandler(ILectura lectura, IUsuarioActual usuario) : IRequestHandler<ObtenerPerfilConsulta, Result<PerfilDto>>
{
    public async Task<Result<PerfilDto>> Handle(ObtenerPerfilConsulta request, CancellationToken cancellationToken)
    {
        var fila = await lectura.PrimeroAsync<PerfilFila>(PerfilFila.Sql, new { UsuarioId = usuario.Id }, cancellationToken);
        return fila is null
            ? Error.NoEncontrado(CodigosError.PerfilNoEncontrado, "Todavía no hay perfil.")
            : fila.ADto();
    }
}
