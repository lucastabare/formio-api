using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Seguimiento;

/// <summary>Datos de seguimiento de varios alumnos a la vez (listas y dashboard): último pesaje, plan activo y adherencia.</summary>
public sealed class ResumenAlumnos(IFormioDbContext db, IReloj reloj)
{
    public async Task<Dictionary<Guid, UltimoPesajeDto>> UltimosPesajesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var pesajes = await db.Pesajes.AsNoTracking()
            .Where(p => ids.Contains(p.UsuarioId))
            .Select(p => new { p.UsuarioId, p.FechaHora, p.Fecha, p.PesoKg })
            .ToListAsync(ct);
        return pesajes
            .GroupBy(p => p.UsuarioId)
            .ToDictionary(g => g.Key, g =>
            {
                var ultimo = g.MaxBy(p => p.FechaHora)!;
                return new UltimoPesajeDto(ultimo.Fecha, ultimo.PesoKg);
            });
    }

    public async Task<Dictionary<Guid, PlanResumenDto>> PlanesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var planes = await PlanesActivosAsync(ids, ct);
        return planes.ToDictionary(p => p.Key, p => ResumenDe(p.Value, hoy));
    }

    public static PlanResumenDto ResumenDe(PlanEntrenamiento plan, DateOnly hoy) => new(
        plan.Id, plan.NombreVisible, plan.Origen, plan.SemanaVigente(hoy), plan.CantidadSemanas, plan.EstaTerminado(hoy), plan.FechaInicio);

    /// <summary>
    /// Días con sesión de gym completada sobre días planificados, en los 7 días anteriores a hoy (hoy no cuenta: el
    /// día todavía no terminó). Planificado: día de entrenamiento del plan activo o, sin plan, día de gym del perfil.
    /// </summary>
    public async Task<Dictionary<Guid, AdherenciaDto>> AdherenciaAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var hasta = reloj.Hoy.AddDays(-1);
        var desde = hasta.AddDays(-6);
        var planificados = await DiasPlanificadosAsync(ids, desde, hasta, ct);
        var hechas = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => ids.Contains(s.UsuarioId) && s.Estado == EstadoSesion.Completada && s.Fecha >= desde && s.Fecha <= hasta)
            .Select(s => new { s.UsuarioId, s.Fecha })
            .Distinct()
            .ToListAsync(ct);

        return ids.Distinct().ToDictionary(id => id, id =>
            AdherenciaDto.Calcular(hechas.Count(h => h.UsuarioId == id), planificados.GetValueOrDefault(id)?.Count ?? 0));
    }

    /// <summary>Días de entrenamiento planificados de cada alumno entre dos fechas (inclusive).</summary>
    public async Task<Dictionary<Guid, IReadOnlyList<DateOnly>>> DiasPlanificadosAsync(
        IReadOnlyCollection<Guid> ids, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var planes = await PlanesActivosAsync(ids, ct);
        var perfiles = await db.Perfiles.AsNoTracking().Where(p => ids.Contains(p.UsuarioId)).ToListAsync(ct);
        var resultado = new Dictionary<Guid, IReadOnlyList<DateOnly>>();
        foreach (var perfil in perfiles)
        {
            var plan = planes.GetValueOrDefault(perfil.UsuarioId);
            var dias = new List<DateOnly>();
            for (var d = desde; d <= hasta; d = d.AddDays(1))
            {
                var programado = plan is null
                    ? perfil.DiasGym.Contains(d.DayOfWeek)
                    : plan.EsDiaDeEntrenamiento(d, perfil.DiasGym, perfil.DiaCardio);
                if (programado)
                {
                    dias.Add(d);
                }
            }

            resultado[perfil.UsuarioId] = dias;
        }

        return resultado;
    }

    private async Task<Dictionary<Guid, PlanEntrenamiento>> PlanesActivosAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var planes = await db.PlanesEntrenamiento.AsNoTracking()
            .Include(p => p.Rutinas).ThenInclude(r => r.Ejercicios)
            .Where(p => ids.Contains(p.UsuarioId) && p.Activo)
            .ToListAsync(ct);
        return planes.GroupBy(p => p.UsuarioId).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.FechaCreacion).First());
    }
}
