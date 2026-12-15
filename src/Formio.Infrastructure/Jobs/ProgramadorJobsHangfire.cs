using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Hangfire;

namespace Formio.Infrastructure.Jobs;

public sealed class ProgramadorJobsHangfire(IRecurringJobManager recurrentes, IBackgroundJobClient cola, IReloj reloj) : IProgramadorJobs
{
    public const string JobRecordatoriosDia = "formio-recordatorios-dia";
    public const string JobVerificarPeso = "formio-verificar-peso";
    public const string JobVerificarGym = "formio-verificar-gym";
    public const string JobVerificarComidas = "formio-verificar-comidas";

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
    }

    public string EncolarImportacionEjercicios() => cola.Enqueue<JobsFormio>(j => j.ImportarEjerciciosAsync());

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
