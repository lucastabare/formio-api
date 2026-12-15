using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Hangfire;

namespace Formio.Infrastructure.Jobs;

public sealed class ProgramadorJobsHangfire(IRecurringJobManager recurrentes, IReloj reloj) : IProgramadorJobs
{
    public const string JobRecordatoriosDia = "formio-recordatorios-dia";
    public const string JobVerificarPeso = "formio-verificar-peso";
    public const string JobVerificarGym = "formio-verificar-gym";
    public const string JobVerificarComidas = "formio-verificar-comidas";
    public const string JobAvisoCinta = "formio-aviso-cinta";
    public const string JobSeguimientoCinta = "formio-seguimiento-cinta";

    public void ProgramarRecordatorios(Perfil perfil)
    {
        var opciones = new RecurringJobOptions { TimeZone = reloj.Zona };

        recurrentes.AddOrUpdate<JobsFormio>(JobRecordatoriosDia, j => j.GenerarRecordatoriosDelDiaAsync(), "5 0 * * *", opciones);
        recurrentes.AddOrUpdate<JobsFormio>(JobVerificarPeso, j => j.VerificarRecordatorioAsync(TipoRecordatorio.Peso),
            CronDiario(perfil.HoraLimitePeso), opciones);
        recurrentes.AddOrUpdate<JobsFormio>(JobVerificarComidas, j => j.VerificarRecordatorioAsync(TipoRecordatorio.Comidas),
            CronDiario(perfil.HoraRecordatorioComidas), opciones);

        var cronGym = CronGym(perfil);
        if (cronGym is null)
        {
            recurrentes.RemoveIfExists(JobVerificarGym);
        }
        else
        {
            recurrentes.AddOrUpdate<JobsFormio>(JobVerificarGym, j => j.VerificarRecordatorioAsync(TipoRecordatorio.Gym), cronGym, opciones);
        }

        var cronAviso = CronCinta(perfil, TipoRecordatorio.Cinta);
        var cronSeguimiento = CronCinta(perfil, TipoRecordatorio.CintaSeguimiento);
        if (cronAviso is null || cronSeguimiento is null)
        {
            recurrentes.RemoveIfExists(JobAvisoCinta);
            recurrentes.RemoveIfExists(JobSeguimientoCinta);
        }
        else
        {
            recurrentes.AddOrUpdate<JobsFormio>(JobAvisoCinta, j => j.VerificarRecordatorioAsync(TipoRecordatorio.Cinta), cronAviso, opciones);
            recurrentes.AddOrUpdate<JobsFormio>(JobSeguimientoCinta,
                j => j.VerificarRecordatorioAsync(TipoRecordatorio.CintaSeguimiento), cronSeguimiento, opciones);
        }
    }

    /// <summary>Cron de los recordatorios de cinta, los días de daily. Null si no tiene cinta o no hay días.</summary>
    public static string? CronCinta(Perfil perfil, TipoRecordatorio tipo)
    {
        var dias = perfil.DiasDaily;
        if (!perfil.TieneCinta || dias.Count == 0)
        {
            return null;
        }

        var hora = ServicioRecordatorios.HoraDe(perfil, tipo);
        return $"{hora.Minute} {hora.Hour} * * {string.Join(',', dias.Select(d => (int)d).Order())}";
    }

    public static string CronDiario(TimeOnly hora) => $"{hora.Minute} {hora.Hour} * * *";

    public static string? CronGym(Perfil perfil)
    {
        var dias = perfil.DiasGym.ToList();
        if (perfil.DiaCardio is { } cardio)
        {
            dias.Add(cardio);
        }

        if (dias.Count == 0)
        {
            return null;
        }

        var hora = ServicioRecordatorios.HoraVerificacionGym(perfil.HoraGym);
        return $"{hora.Minute} {hora.Hour} * * {string.Join(',', dias.Distinct().Select(d => (int)d).Order())}";
    }
}
