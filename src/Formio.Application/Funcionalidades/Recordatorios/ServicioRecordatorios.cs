using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Plan;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Recordatorios;

public sealed class ServicioRecordatorios(IFormioDbContext db, IReloj reloj, ServicioRutinaDelDia rutinas)
{
    public const int HorasDespuesDelGym = 2;

    public static TimeOnly HoraDe(Domain.Entidades.Perfil perfil, TipoRecordatorio tipo) => tipo switch
    {
        TipoRecordatorio.Peso => perfil.HoraLimitePeso,
        TipoRecordatorio.Gym => HoraVerificacionGym(perfil.HoraGym),
        _ => perfil.HoraRecordatorioComidas
    };

    public static TimeOnly HoraVerificacionGym(TimeOnly horaGym) =>
        horaGym.Hour + HorasDespuesDelGym >= 24 ? new TimeOnly(23, 59) : horaGym.AddHours(HorasDespuesDelGym);

    public async Task<Recordatorio> ObtenerOCrearAsync(DateOnly fecha, TipoRecordatorio tipo, Domain.Entidades.Perfil perfil, CancellationToken ct)
    {
        var existente = db.Recordatorios.Local.FirstOrDefault(r => r.Fecha == fecha && r.Tipo == tipo)
            ?? await db.Recordatorios.FirstOrDefaultAsync(r => r.Fecha == fecha && r.Tipo == tipo, ct);
        if (existente is not null)
        {
            return existente;
        }

        var nuevo = Recordatorio.Crear(fecha, tipo, HoraDe(perfil, tipo));
        db.Recordatorios.Add(nuevo);
        return nuevo;
    }

    public async Task CumplirAsync(DateOnly fecha, TipoRecordatorio tipo, CancellationToken ct)
    {
        var perfil = await db.PerfilAsync(ct);
        if (perfil is null)
        {
            return;
        }

        var existente = await db.Recordatorios.FirstOrDefaultAsync(r => r.Fecha == fecha && r.Tipo == tipo, ct);
        if (existente is null && fecha != reloj.Hoy)
        {
            return;
        }

        var recordatorio = existente ?? await ObtenerOCrearAsync(fecha, tipo, perfil, ct);
        recordatorio.MarcarCumplido(reloj.Ahora);
        await db.SaveChangesAsync(ct);
    }

    public async Task GenerarDelDiaAsync(DateOnly fecha, CancellationToken ct)
    {
        var perfil = await db.PerfilAsync(ct);
        if (perfil is null)
        {
            return;
        }

        await ObtenerOCrearAsync(fecha, TipoRecordatorio.Peso, perfil, ct);
        await ObtenerOCrearAsync(fecha, TipoRecordatorio.Comidas, perfil, ct);
        if (await rutinas.EsDiaDeEntrenamientoAsync(fecha, ct))
        {
            await ObtenerOCrearAsync(fecha, TipoRecordatorio.Gym, perfil, ct);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> VerificarAsync(TipoRecordatorio tipo, CancellationToken ct)
    {
        var perfil = await db.PerfilAsync(ct);
        if (perfil is null)
        {
            return false;
        }

        var hoy = reloj.Hoy;
        if (tipo == TipoRecordatorio.Gym && !await rutinas.EsDiaDeEntrenamientoAsync(hoy, ct))
        {
            return false;
        }

        var recordatorio = await ObtenerOCrearAsync(hoy, tipo, perfil, ct);
        if (recordatorio.Estado != EstadoRecordatorio.Pendiente)
        {
            await db.SaveChangesAsync(ct);
            return false;
        }

        var (cumplido, titulo, mensaje) = tipo switch
        {
            TipoRecordatorio.Peso => await VerificarPesoAsync(hoy, ct),
            TipoRecordatorio.Gym => await VerificarGymAsync(hoy, ct),
            _ => await VerificarComidasAsync(hoy, ct)
        };

        if (cumplido)
        {
            recordatorio.MarcarCumplido(reloj.Ahora);
            await db.SaveChangesAsync(ct);
            return false;
        }

        var notificacion = Notificacion.Crear(TipoNotificacion.Recordatorio, titulo, mensaje, reloj.Ahora, recordatorio.Id);
        db.Notificaciones.Add(notificacion);
        recordatorio.MarcarNotificado(notificacion.Id, reloj.Ahora);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<(bool, string, string)> VerificarPesoAsync(DateOnly hoy, CancellationToken ct)
    {
        var hayPeso = await db.Pesajes.AnyAsync(p => p.Fecha == hoy, ct);
        return (hayPeso, "No cargaste el peso de hoy", "Pesate y cargalo para mantener la tendencia al día.");
    }

    private async Task<(bool, string, string)> VerificarGymAsync(DateOnly hoy, CancellationToken ct)
    {
        var completo = await db.SesionesEntrenamiento.AnyAsync(s => s.Fecha == hoy && s.Estado == EstadoSesion.Completada, ct);
        var dia = await rutinas.ResolverAsync(hoy, ct);
        var detalle = dia.Rutina is null ? string.Empty : $"Rutina {dia.Rutina.Codigo}: {dia.Rutina.Nombre}. ";
        return (completo, "Hoy tocaba gym", $"{detalle}Si ya entrenaste, finalizá la sesión en la app.");
    }

    private async Task<(bool, string, string)> VerificarComidasAsync(DateOnly hoy, CancellationToken ct)
    {
        var cantidad = await db.Comidas.CountAsync(c => c.Fecha == hoy, ct);
        var detalle = cantidad switch
        {
            0 => "Hoy no cargaste ninguna comida.",
            1 => "Hoy cargaste una sola comida.",
            _ => $"Hoy cargaste {cantidad} comidas."
        };
        return (cantidad >= 2, "Cargá tus comidas", $"{detalle} Sumalas para ver cómo cerrás el día.");
    }
}
