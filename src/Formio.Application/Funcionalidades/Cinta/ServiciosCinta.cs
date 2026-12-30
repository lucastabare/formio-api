using System.Globalization;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Calculos;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Cinta;

public sealed record SesionCintaDto(
    Guid Id,
    DateOnly Fecha,
    DateTime FechaHoraInicio,
    int Minutos,
    decimal VelocidadKmh,
    decimal InclinacionPct,
    decimal PesoKgUsado,
    decimal KcalEstimadas,
    string? Nota)
{
    public static SesionCintaDto De(SesionCinta s) =>
        new(s.Id, s.Fecha, s.FechaHoraInicio, s.Minutos, s.VelocidadKmh, s.InclinacionPct, s.PesoKgUsado, s.KcalEstimadas, s.Nota);
}

public sealed record ObjetivoCintaDto(
    int Nivel,
    int Minutos,
    decimal VelocidadMinKmh,
    decimal VelocidadMaxKmh,
    decimal InclinacionMinPct,
    decimal InclinacionMaxPct,
    decimal? KcalEstimadas)
{
    /// <summary>Kcal estimadas con la velocidad y la inclinación del medio del rango.</summary>
    public static ObjetivoCintaDto De(ObjetivoCinta o, decimal? pesoKg) => new(
        o.Nivel, o.Minutos, o.VelocidadMinKmh, o.VelocidadMaxKmh, o.InclinacionMinPct, o.InclinacionMaxPct,
        pesoKg is null ? null : CalculadoraGasto.KcalCaminata(o.Minutos, o.VelocidadMediaKmh, o.InclinacionMediaPct, pesoKg.Value));
}

public sealed record SemanaCintaHoyDto(int Numero, DateOnly Inicio, int DiasCompletos, int DiasParaAvanzar);

public sealed record HechoCintaDto(IReadOnlyList<SesionCintaDto> Sesiones, int Minutos, decimal Kcal, bool Cumplido);

public sealed record CintaHoyDto(
    DateOnly Fecha,
    bool TieneCinta,
    bool EsDiaDaily,
    TimeOnly HoraDaily,
    ObjetivoCintaDto Objetivo,
    SemanaCintaHoyDto Semana,
    HechoCintaDto Hecho);

/// <summary>Plan de cinta y lo hecho en el día.</summary>
public sealed class ServicioCinta(IFormioDbContext db, IUsuarioActual usuario)
{
    private static readonly CultureInfo Argentina = CultureInfo.GetCultureInfo("es-AR");

    public async Task<EstadoPlanCinta> EstadoAsync(DateOnly hoy, CancellationToken ct)
    {
        var sesiones = await db.SesionesCinta.AsNoTracking()
            .Where(s => s.UsuarioId == usuario.Id && s.Fecha <= hoy)
            .Select(s => new { s.Fecha, s.Minutos })
            .ToListAsync(ct);
        return PlanCinta.Calcular(sesiones.Select(s => (s.Fecha, s.Minutos)), hoy);
    }

    public async Task<CintaHoyDto> HoyAsync(DateOnly hoy, CancellationToken ct)
    {
        var perfil = await db.Perfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UsuarioId == usuario.Id, ct);
        var estado = await EstadoAsync(hoy, ct);
        var sesiones = (await db.SesionesCinta.AsNoTracking().Where(s => s.UsuarioId == usuario.Id && s.Fecha == hoy).ToListAsync(ct))
            .OrderBy(s => s.FechaHoraInicio)
            .ToList();
        var minutos = sesiones.Sum(s => s.Minutos);

        return new CintaHoyDto(
            hoy,
            perfil?.TieneCinta ?? true,
            perfil?.EsDiaDaily(hoy) ?? false,
            perfil?.HoraDaily ?? Domain.Entidades.Perfil.HoraDailyDefault,
            ObjetivoCintaDto.De(estado.Objetivo, perfil?.PesoActualKg),
            new SemanaCintaHoyDto(estado.SemanaActual.Numero, estado.SemanaActual.Inicio, estado.SemanaActual.DiasCompletos, PlanCinta.DiasParaAvanzar),
            new HechoCintaDto(
                sesiones.Select(SesionCintaDto.De).ToList(),
                minutos,
                sesiones.Sum(s => s.KcalEstimadas),
                minutos >= estado.Objetivo.Minutos));
    }

    /// <summary>"15 min a 3,0 km/h con 0 % de inclinación" (rangos en el nivel 4).</summary>
    public static string Describir(ObjetivoCinta o)
    {
        static string Rango(decimal min, decimal max, string formato) =>
            min == max ? min.ToString(formato, Argentina) : $"{min.ToString(formato, Argentina)}–{max.ToString(formato, Argentina)}";

        return $"{o.Minutos} min a {Rango(o.VelocidadMinKmh, o.VelocidadMaxKmh, "0.0")} km/h " +
               $"con {Rango(o.InclinacionMinPct, o.InclinacionMaxPct, "0.#")} % de inclinación";
    }
}

/// <summary>Kcal quemadas en el día (cinta + gym) en <see cref="ResumenDiario"/>.</summary>
public sealed class ServicioActividad(IFormioDbContext db, IReloj reloj, IUsuarioActual usuario)
{
    /// <summary>El último pesaje hasta <paramref name="fecha"/>; si no hay, el primero. Null sin pesajes.</summary>
    public async Task<decimal?> PesoParaAsync(DateOnly fecha, CancellationToken ct) =>
        await db.Pesajes.AsNoTracking().Where(p => p.UsuarioId == usuario.Id && p.Fecha <= fecha)
            .OrderByDescending(p => p.FechaHora).Select(p => (decimal?)p.PesoKg).FirstOrDefaultAsync(ct)
        ?? await db.Pesajes.AsNoTracking().Where(p => p.UsuarioId == usuario.Id)
            .OrderBy(p => p.FechaHora).Select(p => (decimal?)p.PesoKg).FirstOrDefaultAsync(ct);

    public async Task RecalcularDiaAsync(DateOnly fecha, CancellationToken ct)
    {
        var cinta = (await db.SesionesCinta.AsNoTracking().Where(s => s.UsuarioId == usuario.Id && s.Fecha == fecha).Select(s => s.KcalEstimadas).ToListAsync(ct)).Sum();

        var sesionesGym = await db.SesionesEntrenamiento.AsNoTracking()
            .Where(s => s.UsuarioId == usuario.Id && s.Fecha == fecha && s.Estado == EstadoSesion.Completada && s.FechaHoraFin != null)
            .Select(s => new { s.CodigoRutina, s.FechaHoraInicio, Fin = s.FechaHoraFin!.Value })
            .ToListAsync(ct);
        var gym = 0m;
        if (sesionesGym.Count > 0 && await PesoParaAsync(fecha, ct) is { } peso)
        {
            gym = sesionesGym.Sum(s => CalculadoraGasto.KcalSesionGym(s.CodigoRutina, peso, (decimal)(s.Fin - s.FechaHoraInicio).TotalMinutes));
        }

        var resumen = await db.ResumenesDiarios.FirstOrDefaultAsync(r => r.UsuarioId == usuario.Id && r.Fecha == fecha, ct);
        if (resumen is null)
        {
            var perfil = await db.PerfilAsync(usuario.Id, ct);
            resumen = ResumenDiario.Crear(usuario.Id, fecha);
            resumen.Actualizar(Nutrientes.Cero, 0, perfil?.KcalObjetivo, perfil?.ProteinaObjetivoG, reloj.Ahora);
            db.ResumenesDiarios.Add(resumen);
        }

        resumen.ActualizarActividad(cinta, gym, reloj.Ahora);
        await db.SaveChangesAsync(ct);
    }
}
