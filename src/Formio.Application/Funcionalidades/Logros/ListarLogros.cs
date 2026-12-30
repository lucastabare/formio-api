using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Logros;

public sealed class LogroDto
{
    public Guid Id { get; init; }
    public TipoLogro Tipo { get; init; }
    public string Titulo { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public decimal Valor { get; init; }
    public DateTime Fecha { get; init; }
}

public sealed record ListarLogrosConsulta : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<IReadOnlyList<LogroDto>>>;

public sealed class ListarLogrosHandler(ILectura lectura, IUsuarioActual usuario) : IRequestHandler<ListarLogrosConsulta, Result<IReadOnlyList<LogroDto>>>
{
    private const string Sql = "SELECT `Id`, `Tipo`, `Titulo`, `Descripcion`, `Valor`, `Fecha` FROM `Logros` WHERE `UsuarioId` = @UsuarioId ORDER BY `Fecha` DESC";

    public async Task<Result<IReadOnlyList<LogroDto>>> Handle(ListarLogrosConsulta request, CancellationToken cancellationToken) =>
        Result.Exito(await lectura.ListarAsync<LogroDto>(Sql, new { UsuarioId = usuario.Id }, cancellationToken));
}
