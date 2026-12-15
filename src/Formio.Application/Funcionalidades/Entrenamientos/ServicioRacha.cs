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

        var diasGym = perfil?.DiasGym ?? [];
        var diaCardio = perfil?.DiaCardio;
        Func<DateOnly, bool> programado = plan is null
            ? d => diasGym.Contains(d.DayOfWeek)
            : d => CalendarioPlan.EsDiaDeEntrenamiento(d, plan.FechaInicio, diasGym, diaCardio);

        DateOnly? desde = plan?.FechaInicio ?? (completadas.Count == 0 ? hoy : completadas.Min());
        var resultado = CalculadoraRacha.Calcular(completadas, programado, hoy, desde);

        var racha = await db.Rachas.FirstOrDefaultAsync(r => r.Tipo == TipoRacha.Gym, ct);
        if (racha is null)
        {
            racha = Racha.Crear(TipoRacha.Gym);
            db.Rachas.Add(racha);
        }

        racha.Actualizar(resultado.Actual, resultado.UltimaFecha, reloj.Ahora);
        await db.SaveChangesAsync(ct);
        return racha;
    }
}
