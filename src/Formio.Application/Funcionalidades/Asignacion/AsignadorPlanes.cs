using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Plantillas;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Asignacion;

/// <summary>Asigna una plantilla (copia del árbol) a alumnos visibles y activos, cerrando su plan activo.</summary>
public interface IAsignadorPlanes
{
    Task<Result<IReadOnlyList<PlanAsignadoDto>>> AsignarAsync(Guid plantillaId, IReadOnlyList<Guid> alumnoIds, DateOnly fechaInicio, CancellationToken ct);
}

public sealed class AsignadorPlanes(
    IFormioDbContext db, IUsuarioActual actual, IReloj reloj, ServicioVisibilidad visibilidad, ServicioPlantillas plantillas)
    : IAsignadorPlanes
{
    public async Task<Result<IReadOnlyList<PlanAsignadoDto>>> AsignarAsync(
        Guid plantillaId, IReadOnlyList<Guid> alumnoIds, DateOnly fechaInicio, CancellationToken ct)
    {
        var plantilla = await plantillas.CargarAsync(plantillaId, ct, seguimiento: false);
        if (plantilla is null)
        {
            return Error.NoEncontrado(CodigosError.PlantillaNoEncontrada, "No existe esa plantilla.");
        }

        var ids = alumnoIds.Distinct().ToList();
        var alumnos = await visibilidad.Alumnos().Where(u => ids.Contains(u.Id)).ToListAsync(ct);
        if (ids.Count == 0 || alumnos.Count != ids.Count)
        {
            return ErroresAsignacion.AlumnoNoEncontrado;
        }

        var inactivo = alumnos.FirstOrDefault(a => !a.Activo);
        if (inactivo is not null)
        {
            return Error.Conflicto(
                CodigosError.UsuarioDesactivado, $"{inactivo.Nombre} {inactivo.Apellido} está desactivado: activalo antes de asignarle un plan.");
        }

        var arbol = plantilla.Arbol();
        var nombres = await NombresEjerciciosAsync(db, arbol.SelectMany(s => s.Rutinas).SelectMany(r => r.Ejercicios).Select(e => e.EjercicioId), ct);
        var activos = await db.PlanesEntrenamiento.Where(p => ids.Contains(p.UsuarioId) && p.Activo).ToListAsync(ct);

        var resultado = new List<PlanAsignadoDto>();
        foreach (var alumno in alumnos)
        {
            var anteriores = activos.Where(p => p.UsuarioId == alumno.Id).OrderByDescending(p => p.FechaCreacion).ToList();
            anteriores.ForEach(p => p.Cerrar(reloj.Hoy));
            var plan = PlanEntrenamiento.Asignar(
                alumno.Id, plantilla.Id, plantilla.Nombre, plantilla.Descripcion, arbol, fechaInicio, actual.Id,
                id => nombres.GetValueOrDefault(id, "Ejercicio"), reloj.Ahora);
            db.PlanesEntrenamiento.Add(plan);
            resultado.Add(new PlanAsignadoDto(alumno.Id, plan.Id, anteriores.FirstOrDefault()?.Id));
        }

        await db.SaveChangesAsync(ct);
        return resultado;
    }

    /// <summary>Nombre en español de cada ejercicio (lo que se copia al plan del alumno).</summary>
    internal static Task<Dictionary<Guid, string>> NombresEjerciciosAsync(IFormioDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        return db.Ejercicios.AsNoTracking()
            .Where(e => lista.Contains(e.Id))
            .Select(e => new { e.Id, Nombre = e.NombreEs ?? e.Nombre })
            .ToDictionaryAsync(e => e.Id, e => e.Nombre, ct);
    }
}

internal static class ErroresAsignacion
{
    public static Error PlanNoEncontrado => Error.NoEncontrado(CodigosError.PlanNoEncontrado, "El alumno no tiene un plan activo.");

    public static Error AlumnoNoEncontrado => Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe ese alumno o no es tuyo.");
}
