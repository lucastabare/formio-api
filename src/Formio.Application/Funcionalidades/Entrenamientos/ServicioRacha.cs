using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Calculos;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Entrenamientos;

public sealed class ServicioRacha(IFormioDbContext db, IReloj reloj)
{
    public async Task<Racha> RecalcularAsync(CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var perfil = await db.PerfilAsync(ct);
        var plan = await db.PlanesEntrenamiento.AsNoTracking()
            .Where(p => p.Activo).OrderByDescending(p => p.FechaCreacion).FirstOrDefaultAsync(ct);

        var limite = hoy.AddDays(-CalculadoraRacha.DiasMaximos);
        var completadas = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => s.Estado == EstadoSesion.Completada && s.Fecha >= limite && s.Fecha <= hoy)
            .Select(s => s.Fecha)
            .Distinct()
            .ToListAsync(ct);

        var programado = DiaDeGym(perfil, plan);
        DateOnly? desde = plan?.FechaInicio ?? (completadas.Count == 0 ? hoy : completadas.Min());
        var resultado = CalculadoraRacha.Calcular(completadas, programado, hoy, desde);
        return await GuardarAsync(TipoRacha.Gym, resultado, ct);
    }

    /// <summary>
    /// Días seguidos con actividad (cinta o gym completado). Son días programados los de daily con cinta y los de
    /// entrenamiento; un día no programado sin actividad no corta la racha.
    /// </summary>
    public async Task<Racha> RecalcularActividadAsync(CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var perfil = await db.PerfilAsync(ct);
        var plan = await db.PlanesEntrenamiento.AsNoTracking()
            .Where(p => p.Activo).OrderByDescending(p => p.FechaCreacion).FirstOrDefaultAsync(ct);

        var limite = hoy.AddDays(-CalculadoraRacha.DiasMaximos);
        var gym = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => s.Estado == EstadoSesion.Completada && s.Fecha >= limite && s.Fecha <= hoy)
            .Select(s => s.Fecha)
            .Distinct()
            .ToListAsync(ct);
        var cinta = await db.SesionesCinta.AsNoTracking()
            .Where(s => s.Fecha >= limite && s.Fecha <= hoy)
            .Select(s => s.Fecha)
            .Distinct()
            .ToListAsync(ct);
        var completadas = gym.Union(cinta).ToList();

        var diaDeGym = DiaDeGym(perfil, plan);
        bool Programado(DateOnly d) => (perfil?.EsDiaDaily(d) ?? false) || diaDeGym(d);

        var desde = completadas.Count == 0 ? hoy : completadas.Min();
        var resultado = CalculadoraRacha.Calcular(completadas, Programado, hoy, desde);
        return await GuardarAsync(TipoRacha.Actividad, resultado, ct);
    }

    private static Func<DateOnly, bool> DiaDeGym(Domain.Entidades.Perfil? perfil, PlanEntrenamiento? plan)
    {
        var diasGym = perfil?.DiasGym ?? [];
        var diaCardio = perfil?.DiaCardio;
        return plan is null
            ? d => diasGym.Contains(d.DayOfWeek)
            : d => CalendarioPlan.EsDiaDeEntrenamiento(d, plan.FechaInicio, diasGym, diaCardio);
    }

    private async Task<Racha> GuardarAsync(TipoRacha tipo, ResultadoRacha resultado, CancellationToken ct)
    {
        var racha = await db.Rachas.FirstOrDefaultAsync(r => r.Tipo == tipo, ct);
        if (racha is null)
        {
            racha = Racha.Crear(tipo);
            db.Rachas.Add(racha);
        }

        racha.Actualizar(resultado.Actual, resultado.UltimaFecha, reloj.Ahora);
        await db.SaveChangesAsync(ct);
        return racha;
    }
}
