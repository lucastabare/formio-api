using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Formio.Infrastructure.Persistencia;

internal static class Mapeo
{
    public static void Base<T>(this EntityTypeBuilder<T> b, string tabla) where T : Entidad
    {
        b.ToTable(tabla);
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).ValueGeneratedNever();
        b.Ignore(e => e.Eventos);
    }

    public const string Peso = "decimal(5,2)";
    public const string Medida = "decimal(5,1)";
    public const string Nutriente = "decimal(7,2)";
}

// Relaciones: cada FK de Formio.Db/Tables/*.sql está declarada acá con el mismo ON DELETE, para que EF ordene los
// INSERT/UPDATE/DELETE de un mismo SaveChanges (padre antes que hijo). ModeloEfTests compara el modelo con los scripts.

internal sealed class UsuarioConfig : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> b)
    {
        b.Base("Usuarios");
        b.Property(e => e.Email).HasMaxLength(256);
        b.Property(e => e.PasswordHash).HasMaxLength(100);
        b.HasIndex(e => e.Email).IsUnique();
    }
}

internal sealed class RefreshTokenConfig : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.Base("RefreshTokens");
        b.Property(e => e.TokenHash).HasMaxLength(64);
        b.HasIndex(e => e.TokenHash).IsUnique();
        b.Ignore(e => e.EstaRevocado);
        b.HasOne<Usuario>().WithMany().HasForeignKey(e => e.UsuarioId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PerfilConfig : IEntityTypeConfiguration<Perfil>
{
    public void Configure(EntityTypeBuilder<Perfil> b)
    {
        b.Base("Perfiles");
        b.HasOne<Usuario>().WithOne().HasForeignKey<Perfil>(e => e.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        b.Property(e => e.AlturaCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.PesoObjetivoKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.RitmoObjetivoKgSemana).HasColumnType("decimal(3,2)");
        b.Property(e => e.DiasGymTexto).HasMaxLength(20);
        b.Property(e => e.PesoActualKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.PesoInicialKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.PesoInicialManualKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.DiasDailyTexto).HasMaxLength(20);
        b.Property(e => e.PesoMinimoKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.Imc).HasColumnType("decimal(4,1)");
        b.Property(e => e.PorcentajeGrasa).HasColumnType("decimal(4,1)");
        b.Property(e => e.KgBajados).HasColumnType(Mapeo.Peso);
        b.Property(e => e.KgParaObjetivo).HasColumnType(Mapeo.Peso);
        b.Property(e => e.ProgresoObjetivoPct).HasColumnType("decimal(4,1)");
        b.Ignore(e => e.DiasGym);
        b.Ignore(e => e.DiasDaily);
        b.Ignore(e => e.EstaCompleto);
    }
}

internal sealed class AlimentoNoConsumidoConfig : IEntityTypeConfiguration<AlimentoNoConsumido>
{
    public void Configure(EntityTypeBuilder<AlimentoNoConsumido> b)
    {
        b.Base("AlimentosNoConsumidos");
        b.Property(e => e.Nombre).HasMaxLength(100);
        b.Property(e => e.ExcepcionesTexto).HasMaxLength(500);
        b.Ignore(e => e.Excepciones);
    }
}

internal sealed class PesajeConfig : IEntityTypeConfiguration<Pesaje>
{
    public void Configure(EntityTypeBuilder<Pesaje> b)
    {
        b.Base("Pesajes");
        b.Property(e => e.PesoKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.Nota).HasMaxLength(500);
        b.HasIndex(e => e.Fecha);
    }
}

internal sealed class MedicionConfig : IEntityTypeConfiguration<Medicion>
{
    public void Configure(EntityTypeBuilder<Medicion> b)
    {
        b.Base("Mediciones");
        b.Property(e => e.CinturaCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.CuelloCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.CaderaCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.PechoCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.BrazoCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.MusloCm).HasColumnType(Mapeo.Medida);
        b.Property(e => e.PorcentajeGrasa).HasColumnType("decimal(4,1)");
        b.Property(e => e.Nota).HasMaxLength(500);
    }
}

internal sealed class LogroConfig : IEntityTypeConfiguration<Logro>
{
    public void Configure(EntityTypeBuilder<Logro> b)
    {
        b.Base("Logros");
        b.Property(e => e.Titulo).HasMaxLength(120);
        b.Property(e => e.Descripcion).HasMaxLength(500);
        b.Property(e => e.Valor).HasColumnType(Mapeo.Peso);
    }
}

internal sealed class AlimentoConfig : IEntityTypeConfiguration<Alimento>
{
    public void Configure(EntityTypeBuilder<Alimento> b)
    {
        b.Base("Alimentos");
        b.Property(e => e.Nombre).HasMaxLength(120);
        b.Property(e => e.Categoria).HasMaxLength(60);
        b.Property(e => e.KcalPor100g).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.ProteinaPor100g).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.CarbohidratosPor100g).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.GrasaPor100g).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.FibraPor100g).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.GramosPorUnidad).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.NombreUnidad).HasMaxLength(40);
        b.HasIndex(e => e.Nombre).IsUnique();
    }
}

internal sealed class ComidaConfig : IEntityTypeConfiguration<Comida>
{
    public void Configure(EntityTypeBuilder<Comida> b)
    {
        b.Base("Comidas");
        b.Property(e => e.Nota).HasMaxLength(500);
        b.Property(e => e.KcalTotal).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.ProteinaG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.CarbohidratosG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.GrasaG).HasColumnType(Mapeo.Nutriente);
        b.Ignore(e => e.Totales);
        b.HasMany(e => e.Items).WithOne().HasForeignKey(i => i.ComidaId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(e => e.Fecha);
    }
}

internal sealed class ComidaItemConfig : IEntityTypeConfiguration<ComidaItem>
{
    public void Configure(EntityTypeBuilder<ComidaItem> b)
    {
        b.Base("ComidaItems");
        b.Property(e => e.Descripcion).HasMaxLength(200);
        b.Property(e => e.Gramos).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.Kcal).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.ProteinaG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.CarbohidratosG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.GrasaG).HasColumnType(Mapeo.Nutriente);
        b.Ignore(e => e.Nutrientes);
        b.HasOne<Alimento>().WithMany().HasForeignKey(e => e.AlimentoId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ResumenDiarioConfig : IEntityTypeConfiguration<ResumenDiario>
{
    public void Configure(EntityTypeBuilder<ResumenDiario> b)
    {
        b.ToTable("ResumenesDiarios");
        b.HasKey(e => e.Fecha);
        b.Property(e => e.KcalConsumidas).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.ProteinaG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.CarbohidratosG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.GrasaG).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.KcalQuemadasCinta).HasColumnType(Mapeo.Nutriente);
        b.Property(e => e.KcalQuemadasGym).HasColumnType(Mapeo.Nutriente);
        b.Ignore(e => e.KcalQuemadas);
    }
}

internal sealed class SesionCintaConfig : IEntityTypeConfiguration<SesionCinta>
{
    public void Configure(EntityTypeBuilder<SesionCinta> b)
    {
        b.Base("SesionesCinta");
        b.Property(e => e.VelocidadKmh).HasColumnType("decimal(3,1)");
        b.Property(e => e.InclinacionPct).HasColumnType("decimal(3,1)");
        b.Property(e => e.PesoKgUsado).HasColumnType(Mapeo.Peso);
        b.Property(e => e.KcalEstimadas).HasColumnType("decimal(6,1)");
        b.Property(e => e.Nota).HasMaxLength(500);
        b.HasIndex(e => e.Fecha);
    }
}

internal sealed class EjercicioConfig : IEntityTypeConfiguration<Ejercicio>
{
    public void Configure(EntityTypeBuilder<Ejercicio> b)
    {
        b.Base("Ejercicios");
        b.Property(e => e.Fuente).HasMaxLength(40);
        b.Property(e => e.IdExterno).HasMaxLength(120);
        b.Property(e => e.Nombre).HasMaxLength(200);
        b.Property(e => e.NombreEs).HasMaxLength(200);
        b.Property(e => e.GrupoMuscular).HasMaxLength(60);
        b.Property(e => e.GrupoMuscularEs).HasMaxLength(60);
        b.Property(e => e.MusculosSecundarios).HasMaxLength(300);
        b.Property(e => e.Equipamiento).HasMaxLength(60);
        b.Property(e => e.EquipamientoEs).HasMaxLength(60);
        b.Property(e => e.Nivel).HasMaxLength(30);
        b.Property(e => e.Categoria).HasMaxLength(40);
        b.Property(e => e.Mecanica).HasMaxLength(30);
        b.Property(e => e.Imagen1Key).HasMaxLength(300);
        b.Property(e => e.Imagen2Key).HasMaxLength(300);
        b.HasIndex(e => new { e.Fuente, e.IdExterno }).IsUnique();
    }
}

internal sealed class PlanConfig : IEntityTypeConfiguration<PlanEntrenamiento>
{
    public void Configure(EntityTypeBuilder<PlanEntrenamiento> b)
    {
        b.Base("PlanesEntrenamiento");
        b.Property(e => e.Descripcion).HasMaxLength(500);
        b.HasMany(e => e.Rutinas).WithOne().HasForeignKey(r => r.PlanId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Rutinas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RutinaPlanConfig : IEntityTypeConfiguration<RutinaPlan>
{
    public void Configure(EntityTypeBuilder<RutinaPlan> b)
    {
        b.Base("RutinasPlan");
        b.Property(e => e.Codigo).HasMaxLength(20);
        b.Property(e => e.Nombre).HasMaxLength(100);
        b.HasMany(e => e.Ejercicios).WithOne().HasForeignKey(r => r.RutinaId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Ejercicios).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RutinaEjercicioConfig : IEntityTypeConfiguration<RutinaEjercicio>
{
    public void Configure(EntityTypeBuilder<RutinaEjercicio> b)
    {
        b.Base("RutinaEjercicios");
        b.Property(e => e.Clave).HasMaxLength(60);
        b.Property(e => e.Nombre).HasMaxLength(120);
        b.Property(e => e.IncrementoKg).HasColumnType(Mapeo.Peso);
        b.Property(e => e.Notas).HasMaxLength(300);
        b.HasOne<Ejercicio>().WithMany().HasForeignKey(e => e.EjercicioId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class SesionConfig : IEntityTypeConfiguration<SesionEntrenamiento>
{
    public void Configure(EntityTypeBuilder<SesionEntrenamiento> b)
    {
        b.Base("SesionesEntrenamiento");
        b.Property(e => e.CodigoRutina).HasMaxLength(20);
        b.Property(e => e.Nota).HasMaxLength(500);
        b.Ignore(e => e.DuracionMin);
        b.HasOne<RutinaPlan>().WithMany().HasForeignKey(e => e.RutinaId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(e => e.Series).WithOne().HasForeignKey(s => s.SesionId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Series).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(e => e.Fecha);
    }
}

internal sealed class SerieConfig : IEntityTypeConfiguration<SerieEntrenamiento>
{
    public void Configure(EntityTypeBuilder<SerieEntrenamiento> b)
    {
        b.Base("SeriesEntrenamiento");
        b.Property(e => e.Clave).HasMaxLength(60);
        b.Property(e => e.PesoKg).HasColumnType(Mapeo.Peso);
    }
}

internal sealed class RachaConfig : IEntityTypeConfiguration<Racha>
{
    public void Configure(EntityTypeBuilder<Racha> b)
    {
        b.Base("Rachas");
        b.HasIndex(e => e.Tipo).IsUnique();
    }
}

internal sealed class RecordatorioConfig : IEntityTypeConfiguration<Recordatorio>
{
    public void Configure(EntityTypeBuilder<Recordatorio> b)
    {
        b.Base("Recordatorios");
        b.HasIndex(e => new { e.Fecha, e.Tipo }).IsUnique();
        b.HasOne<Notificacion>().WithMany().HasForeignKey(e => e.NotificacionId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class NotificacionConfig : IEntityTypeConfiguration<Notificacion>
{
    public void Configure(EntityTypeBuilder<Notificacion> b)
    {
        b.Base("Notificaciones");
        b.Property(e => e.Titulo).HasMaxLength(120);
        b.Property(e => e.Mensaje).HasMaxLength(500);
    }
}

internal sealed class ConversacionConfig : IEntityTypeConfiguration<ConversacionCoach>
{
    public void Configure(EntityTypeBuilder<ConversacionCoach> b)
    {
        b.Base("ConversacionesCoach");
        b.Property(e => e.Titulo).HasMaxLength(ConversacionCoach.LargoTitulo);
        b.HasMany(e => e.Mensajes).WithOne().HasForeignKey(m => m.ConversacionId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Mensajes).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MensajeConfig : IEntityTypeConfiguration<MensajeCoach>
{
    public void Configure(EntityTypeBuilder<MensajeCoach> b)
    {
        b.Base("MensajesCoach");
        b.Property(e => e.Texto).HasColumnType("text");
        b.Property(e => e.RecetaJson).HasColumnType("json");
    }
}
