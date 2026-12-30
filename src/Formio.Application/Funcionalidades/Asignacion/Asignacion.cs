using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Plantillas;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Asignacion;

/// <summary>
/// Plan de un alumno visto por su profe o el admin. En un plan asignado <c>Semanas</c> es el árbol completo (con ids,
/// para editarlo con PUT); en el automático es solo la semana vigente, con la prescripción de esa semana, y no se edita.
/// </summary>
public sealed record PlanAlumnoDto(
    Guid Id,
    string Nombre,
    string Descripcion,
    OrigenPlan Origen,
    Guid? PlantillaId,
    bool Activo,
    DateOnly FechaInicio,
    DateOnly? FechaFin,
    int SemanaVigente,
    int? CantidadSemanas,
    bool Terminado,
    PersonaRefDto? AsignadoPor,
    bool Editable,
    IReadOnlyList<SemanaArbolDto> Semanas);

public sealed record PlanHistorialDto(
    Guid Id,
    string Nombre,
    OrigenPlan Origen,
    Guid? PlantillaId,
    bool Activo,
    DateOnly FechaInicio,
    DateOnly? FechaFin,
    int? CantidadSemanas,
    int SesionesCompletadas,
    PersonaRefDto? AsignadoPor);

internal sealed class MapeoPlanAlumno(IFormioDbContext db, IReloj reloj, MapeadorArbol mapeador)
{
    public async Task<PlanAlumnoDto> MapearAsync(PlanEntrenamiento plan, CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var semana = Math.Max(plan.SemanaVigente(hoy), 1);
        IReadOnlyList<SemanaArbolDto> semanas;
        if (plan.EsAsignado)
        {
            semanas = await mapeador.MapearAsync(plan.Arbol(), ct);
        }
        else
        {
            // Automático: la semana vigente con su prescripción. Los puestos sin vincular conservan su nombre.
            var rutinas = plan.RutinasDeSemana(semana);
            var nombres = rutinas.SelectMany(r => r.Ejercicios).ToDictionary(e => e.Id, e => e.Nombre);
            var arbol = new SemanaArbol(rutinas.Select(r => new RutinaArbol(
                r.Id, r.Codigo, r.Nombre, null,
                r.Ejercicios.OrderBy(e => e.Orden).Select(e =>
                {
                    var p = e.Prescribir(semana);
                    return new EjercicioArbol(
                        e.Id, e.EjercicioId ?? Guid.Empty, p.Series, p.RepsMin, p.RepsMax, p.DuracionMin, p.DuracionSeg, p.DescansoSeg,
                        string.IsNullOrWhiteSpace(p.Indicacion) ? null : p.Indicacion);
                }).ToList())).ToList());
            var mapeado = (await mapeador.MapearAsync([arbol], ct))[0];
            semanas =
            [
                mapeado with
                {
                    Numero = semana,
                    Rutinas = mapeado.Rutinas.Select(r => r with
                    {
                        Ejercicios = r.Ejercicios.Select(e => e.EjercicioId == Guid.Empty || e.Nombre == "Ejercicio"
                            ? e with { Nombre = nombres.GetValueOrDefault(e.Id, e.Nombre) }
                            : e).ToList()
                    }).ToList()
                }
            ];
        }

        var asignador = plan.AsignadoPorId is { } id
            ? await db.Usuarios.AsNoTracking().Where(u => u.Id == id).Select(u => new PersonaRefDto(u.Id, u.Nombre, u.Apellido)).FirstOrDefaultAsync(ct)
            : null;
        return new PlanAlumnoDto(
            plan.Id, plan.NombreVisible, plan.Descripcion, plan.Origen, plan.PlantillaId, plan.Activo, plan.FechaInicio, plan.FechaFin,
            plan.SemanaVigente(hoy), plan.CantidadSemanas, plan.EstaTerminado(hoy), asignador, plan.EsAsignado && plan.Activo, semanas);
    }
}

// ---------- Asignar una plantilla ----------

public sealed record AsignarPlantillaComando(Guid PlantillaId, IReadOnlyList<Guid> AlumnoIds, DateOnly FechaInicio)
    : IRequest<Result<IReadOnlyList<PlanAsignadoDto>>>;

public sealed class AsignarPlantillaValidador : AbstractValidator<AsignarPlantillaComando>
{
    public AsignarPlantillaValidador(IReloj reloj)
    {
        RuleFor(x => x.AlumnoIds).NotEmpty().WithMessage("Elegí al menos un alumno.")
            .Must(a => a is null || a.Count <= 50).WithMessage("Hasta 50 alumnos por asignación.");
        RuleFor(x => x.FechaInicio)
            .Must(f => f.DayNumber >= reloj.Hoy.DayNumber - 60 && f.DayNumber <= reloj.Hoy.DayNumber + 90)
            .WithMessage("La fecha de inicio tiene que estar entre 60 días atrás y 90 días adelante.");
    }
}

public sealed class AsignarPlantillaHandler(IAsignadorPlanes asignador)
    : IRequestHandler<AsignarPlantillaComando, Result<IReadOnlyList<PlanAsignadoDto>>>
{
    public Task<Result<IReadOnlyList<PlanAsignadoDto>>> Handle(AsignarPlantillaComando request, CancellationToken cancellationToken) =>
        asignador.AsignarAsync(request.PlantillaId, request.AlumnoIds, request.FechaInicio, cancellationToken);
}

// ---------- Plan activo de un alumno ----------

public sealed record ObtenerPlanAlumnoConsulta(Guid AlumnoId) : IRequest<Result<PlanAlumnoDto>>;

public sealed class ObtenerPlanAlumnoHandler(IFormioDbContext db, ServicioVisibilidad visibilidad, IReloj reloj, MapeadorArbol mapeador)
    : IRequestHandler<ObtenerPlanAlumnoConsulta, Result<PlanAlumnoDto>>
{
    public async Task<Result<PlanAlumnoDto>> Handle(ObtenerPlanAlumnoConsulta request, CancellationToken cancellationToken)
    {
        if (!await visibilidad.PuedeVerAlumnoAsync(request.AlumnoId, cancellationToken))
        {
            return ErroresAsignacion.AlumnoNoEncontrado;
        }

        var plan = await db.PlanActivoAsync(request.AlumnoId, cancellationToken);
        return plan is null
            ? ErroresAsignacion.PlanNoEncontrado
            : await new MapeoPlanAlumno(db, reloj, mapeador).MapearAsync(plan, cancellationToken);
    }
}

/// <summary>
/// Edita el plan asignado de un alumno puntual (mismo árbol que una plantilla) sin tocar la plantilla. Los ids que
/// vienen se conservan; una rutina que se saca y tiene sesiones queda archivada. Si el alumno sigue el plan
/// automático, ese se cierra y el árbol pasa a ser un plan asignado nuevo (sin plantilla).
/// </summary>
public sealed record ActualizarPlanAlumnoComando(Guid AlumnoId, string? Nombre, DateOnly? FechaInicio, IReadOnlyList<SemanaArbol> Semanas)
    : IRequest<Result<PlanAlumnoDto>>;

public sealed class ActualizarPlanAlumnoValidador : AbstractValidator<ActualizarPlanAlumnoComando>
{
    public const string NombrePersonalizado = "Plan personalizado";

    public ActualizarPlanAlumnoValidador(IReloj reloj)
    {
        RuleFor(x => x.Nombre).Length(2, 100).When(x => x.Nombre is not null)
            .WithMessage("El nombre tiene que tener entre 2 y 100 caracteres.");
        RuleFor(x => x.FechaInicio)
            .Must(f => f is null || Math.Abs(f.Value.DayNumber - reloj.Hoy.DayNumber) <= 400)
            .WithMessage("La fecha de inicio está demasiado lejos de hoy.");
    }
}

public sealed class ActualizarPlanAlumnoHandler(
    IFormioDbContext db, IUsuarioActual actual, ServicioVisibilidad visibilidad, ServicioPlantillas plantillas, IReloj reloj, MapeadorArbol mapeador)
    : IRequestHandler<ActualizarPlanAlumnoComando, Result<PlanAlumnoDto>>
{
    public async Task<Result<PlanAlumnoDto>> Handle(ActualizarPlanAlumnoComando request, CancellationToken cancellationToken)
    {
        var alumno = await visibilidad.AlumnoAsync(request.AlumnoId, cancellationToken);
        if (alumno is null)
        {
            return ErroresAsignacion.AlumnoNoEncontrado;
        }

        var plan = await db.PlanActivoAsync(alumno.Id, cancellationToken);
        if (plan is null)
        {
            return ErroresAsignacion.PlanNoEncontrado;
        }

        var errores = await plantillas.ValidarAsync(request.Semanas, alumno.ProfeId, cancellationToken);
        if (errores.Count > 0)
        {
            return Error.Validacion(
                CodigosError.Validacion, "El plan tiene errores.", errores.Select(e => new DetalleError(e.Campo, e.Mensaje)).ToList());
        }

        var nombres = await AsignadorPlanes.NombresEjerciciosAsync(
            db, request.Semanas.SelectMany(s => s.Rutinas).SelectMany(r => r.Ejercicios).Select(e => e.EjercicioId), cancellationToken);
        string Nombre(Guid id) => nombres.GetValueOrDefault(id, "Ejercicio");

        if (!plan.EsAsignado)
        {
            // El automático no se edita en el lugar: se cierra (queda en el historial con sus sesiones) y nace uno asignado.
            plan.Cerrar(reloj.Hoy);
            plan = PlanEntrenamiento.Asignar(
                alumno.Id, null, request.Nombre ?? ActualizarPlanAlumnoValidador.NombrePersonalizado, null, request.Semanas,
                request.FechaInicio ?? reloj.Hoy, actual.Id, Nombre, reloj.Ahora);
            db.PlanesEntrenamiento.Add(plan);
        }
        else
        {
            var rutinaIds = plan.Rutinas.Select(r => r.Id).ToList();
            var conSesiones = (await db.SesionesEntrenamiento.AsNoTracking()
                .Where(s => rutinaIds.Contains(s.RutinaId)).Select(s => s.RutinaId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
            plan.ReemplazarArbol(request.Semanas, Nombre, conSesiones.Contains, reloj.Ahora);
            if (!string.IsNullOrWhiteSpace(request.Nombre))
            {
                plan.Renombrar(request.Nombre, reloj.Ahora);
            }

            if (request.FechaInicio is { } inicio && inicio != plan.FechaInicio)
            {
                plan.Reprogramar(inicio, reloj.Ahora);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return await new MapeoPlanAlumno(db, reloj, mapeador).MapearAsync(plan, cancellationToken);
    }
}

// ---------- Historial de planes ----------

public sealed record ListarPlanesAlumnoConsulta(Guid AlumnoId) : IRequest<Result<IReadOnlyList<PlanHistorialDto>>>;

public sealed class ListarPlanesAlumnoHandler(IFormioDbContext db, ServicioVisibilidad visibilidad)
    : IRequestHandler<ListarPlanesAlumnoConsulta, Result<IReadOnlyList<PlanHistorialDto>>>
{
    public async Task<Result<IReadOnlyList<PlanHistorialDto>>> Handle(ListarPlanesAlumnoConsulta request, CancellationToken cancellationToken)
    {
        if (!await visibilidad.PuedeVerAlumnoAsync(request.AlumnoId, cancellationToken))
        {
            return ErroresAsignacion.AlumnoNoEncontrado;
        }

        var planes = await db.PlanesEntrenamiento.AsNoTracking()
            .Where(p => p.UsuarioId == request.AlumnoId)
            .OrderByDescending(p => p.Activo).ThenByDescending(p => p.FechaCreacion)
            .ToListAsync(cancellationToken);
        var ids = planes.Select(p => p.Id).ToList();
        var sesiones = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => s.UsuarioId == request.AlumnoId && s.Estado == EstadoSesion.Completada)
            .Join(db.RutinasPlan.AsNoTracking().Where(r => ids.Contains(r.PlanId)), s => s.RutinaId, r => r.Id, (s, r) => r.PlanId)
            .GroupBy(planId => planId)
            .Select(g => new { PlanId = g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(g => g.PlanId, g => g.Cantidad, cancellationToken);
        var asignadores = planes.Select(p => p.AsignadoPorId).OfType<Guid>().Distinct().ToList();
        var personas = await db.Usuarios.AsNoTracking()
            .Where(u => asignadores.Contains(u.Id))
            .Select(u => new PersonaRefDto(u.Id, u.Nombre, u.Apellido))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        return planes.Select(p => new PlanHistorialDto(
            p.Id, p.NombreVisible, p.Origen, p.PlantillaId, p.Activo, p.FechaInicio, p.FechaFin, p.CantidadSemanas,
            sesiones.GetValueOrDefault(p.Id),
            p.AsignadoPorId is { } a ? personas.GetValueOrDefault(a) : null)).ToList();
    }
}
