using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Balanza;

public sealed record EliminarPesoComando(Guid Id) : IRequest<Result>;

public sealed class EliminarPesoHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<EliminarPesoComando, Result>
{
    public async Task<Result> Handle(EliminarPesoComando request, CancellationToken cancellationToken)
    {
        var pesaje = await db.Pesajes.FirstOrDefaultAsync(p => p.Id == request.Id && p.UsuarioId == usuario.Id, cancellationToken);
        if (pesaje is null)
        {
            return Error.NoEncontrado(CodigosError.PesajeNoEncontrado, "No existe ese pesaje.");
        }

        pesaje.Eliminar();
        db.Pesajes.Remove(pesaje);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Exito();
    }
}
