using Formio.Application.Comunes;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Formio.Application.Funcionalidades.Seguimiento;

/// <summary>Consulta de la app que también puede leer el profe o el admin para la ficha de un alumno.</summary>
public interface IConsultaDeSeguimiento;

/// <summary>
/// Corre una consulta de la app "como el alumno": verifica que el usuario actual (profe o admin) vea al alumno y la
/// envía en un scope nuevo cuyo usuario actual es el alumno. Así la ficha reutiliza exactamente las consultas de la app
/// (mismos DTO y filtros por <c>UsuarioId</c>). Solo acepta consultas marcadas con <see cref="IConsultaDeSeguimiento"/>.
/// </summary>
public sealed class EjecutorComoAlumno(IServiceScopeFactory fabrica, ServicioVisibilidad visibilidad)
{
    public async Task<Result<T>> EnviarAsync<T>(Guid alumnoId, IRequest<Result<T>> consulta, CancellationToken ct)
    {
        if (consulta is not IConsultaDeSeguimiento)
        {
            throw new InvalidOperationException($"{consulta.GetType().Name} no está marcada para seguimiento.");
        }

        if (!await visibilidad.PuedeVerAlumnoAsync(alumnoId, ct))
        {
            return Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe ese alumno o no es tuyo.");
        }

        await using var alcance = fabrica.CreateAsyncScope();
        alcance.ServiceProvider.GetRequiredService<ContextoUsuario>().Establecer(alumnoId, [RolUsuario.Alumno]);
        return await alcance.ServiceProvider.GetRequiredService<ISender>().Send(consulta, ct);
    }
}
