using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Infrastructure.Persistencia;

public sealed class FormioDbContext(
    DbContextOptions<FormioDbContext> options,
    IPublisher publicador,
    IUsuarioActual? usuarioActual = null)
    : DbContext(options), IFormioDbContext
{
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Perfil> Perfiles => Set<Perfil>();
    public DbSet<AlimentoNoConsumido> AlimentosNoConsumidos => Set<AlimentoNoConsumido>();
    public DbSet<Pesaje> Pesajes => Set<Pesaje>();
    public DbSet<Medicion> Mediciones => Set<Medicion>();
    public DbSet<Logro> Logros => Set<Logro>();
    public DbSet<Alimento> Alimentos => Set<Alimento>();
    public DbSet<Comida> Comidas => Set<Comida>();
    public DbSet<ComidaItem> ComidaItems => Set<ComidaItem>();
    public DbSet<ResumenDiario> ResumenesDiarios => Set<ResumenDiario>();
    public DbSet<Ejercicio> Ejercicios => Set<Ejercicio>();
    public DbSet<Plantilla> Plantillas => Set<Plantilla>();
    public DbSet<PlantillaSemana> PlantillaSemanas => Set<PlantillaSemana>();
    public DbSet<PlantillaRutina> PlantillaRutinas => Set<PlantillaRutina>();
    public DbSet<PlantillaEjercicio> PlantillaEjercicios => Set<PlantillaEjercicio>();

    public DbSet<NotaAlumno> NotasAlumno => Set<NotaAlumno>();
    public DbSet<PlanEntrenamiento> PlanesEntrenamiento => Set<PlanEntrenamiento>();
    public DbSet<RutinaPlan> RutinasPlan => Set<RutinaPlan>();
    public DbSet<RutinaEjercicio> RutinaEjercicios => Set<RutinaEjercicio>();
    public DbSet<SesionEntrenamiento> SesionesEntrenamiento => Set<SesionEntrenamiento>();
    public DbSet<SerieEntrenamiento> SeriesEntrenamiento => Set<SerieEntrenamiento>();
    public DbSet<SesionCinta> SesionesCinta => Set<SesionCinta>();
    public DbSet<Racha> Rachas => Set<Racha>();
    public DbSet<Recordatorio> Recordatorios => Set<Recordatorio>();
    public DbSet<Notificacion> Notificaciones => Set<Notificacion>();
    public DbSet<ConversacionCoach> ConversacionesCoach => Set<ConversacionCoach>();
    public DbSet<MensajeCoach> MensajesCoach => Set<MensajeCoach>();

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        AsignarDuenio();

        var entidades = ChangeTracker.Entries<Entidad>()
            .Select(e => e.Entity)
            .Where(e => e.Eventos.Count > 0)
            .ToList();
        var eventos = entidades.SelectMany(e => e.Eventos).ToList();
        entidades.ForEach(e => e.LimpiarEventos());

        var cambios = await base.SaveChangesAsync(cancellationToken);

        foreach (var evento in eventos)
        {
            await publicador.Publish(evento, cancellationToken);
        }

        return cambios;
    }

    /// <summary>Un agregado nuevo sin dueño pertenece al usuario actual (el que hace el request o el del job).</summary>
    private void AsignarDuenio()
    {
        foreach (var entrada in ChangeTracker.Entries<EntidadDeUsuario>().Where(e => e.State == EntityState.Added))
        {
            if (entrada.Entity.UsuarioId != Guid.Empty)
            {
                continue;
            }

            if (usuarioActual is not { Autenticado: true })
            {
                throw new InvalidOperationException(
                    $"No se puede guardar {entrada.Entity.GetType().Name} sin dueño: no hay un usuario actual en el scope.");
            }

            entrada.Entity.AsignarUsuario(usuarioActual.Id);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FormioDbContext).Assembly);
}
