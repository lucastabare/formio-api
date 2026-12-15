using Formio.Domain.Entidades;

namespace Formio.Application.Comunes.Interfaces;

public interface IProgramadorJobs
{
    void ProgramarRecordatorios(Perfil perfil);

    string EncolarImportacionEjercicios();
}
