using Formio.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Comunes.Interfaces;

public interface IFormioDbContext
{
    DbSet<Usuario> Usuarios { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<Perfil> Perfiles { get; }

    DbSet<AlimentoNoConsumido> AlimentosNoConsumidos { get; }

    DbSet<Pesaje> Pesajes { get; }

    DbSet<Medicion> Mediciones { get; }

    DbSet<Logro> Logros { get; }

    DbSet<Alimento> Alimentos { get; }

    DbSet<Comida> Comidas { get; }

    DbSet<ComidaItem> ComidaItems { get; }

    DbSet<ResumenDiario> ResumenesDiarios { get; }

    DbSet<Ejercicio> Ejercicios { get; }

    DbSet<Plantilla> Plantillas { get; }

    DbSet<PlantillaSemana> PlantillaSemanas { get; }

    DbSet<PlantillaRutina> PlantillaRutinas { get; }

    DbSet<PlantillaEjercicio> PlantillaEjercicios { get; }

    DbSet<NotaAlumno> NotasAlumno { get; }

    DbSet<PlanEntrenamiento> PlanesEntrenamiento { get; }

    DbSet<RutinaPlan> RutinasPlan { get; }

    DbSet<RutinaEjercicio> RutinaEjercicios { get; }

    DbSet<SesionEntrenamiento> SesionesEntrenamiento { get; }

    DbSet<SerieEntrenamiento> SeriesEntrenamiento { get; }

    DbSet<SesionCinta> SesionesCinta { get; }

    DbSet<Racha> Rachas { get; }

    DbSet<Recordatorio> Recordatorios { get; }

    DbSet<Notificacion> Notificaciones { get; }

    DbSet<ConversacionCoach> ConversacionesCoach { get; }

    DbSet<MensajeCoach> MensajesCoach { get; }

    Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
