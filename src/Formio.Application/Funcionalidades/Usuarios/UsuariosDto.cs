using Formio.Domain.Entidades;
using Formio.Domain.Enums;

namespace Formio.Application.Funcionalidades.Usuarios;

public sealed record PersonaRefDto(Guid Id, string Nombre, string Apellido)
{
    public static PersonaRefDto De(Usuario u) => new(u.Id, u.Nombre, u.Apellido);
}

public sealed record UltimoPesajeDto(DateOnly Fecha, decimal PesoKg);

public sealed record PlanResumenDto(
    Guid Id,
    string Nombre,
    OrigenPlan Origen,
    int SemanaVigente,
    int? CantidadSemanas,
    bool Terminado,
    DateOnly FechaInicio);

public sealed record AdherenciaDto(int Hechas, int Planificadas, decimal? Pct)
{
    /// <summary>Hechas sobre planificadas, con tope 100 %. Sin días planificados, <c>pct</c> es null.</summary>
    public static AdherenciaDto Calcular(int hechas, int planificadas) =>
        new(hechas, planificadas, planificadas == 0 ? null : Math.Round(Math.Min(hechas, planificadas) * 100m / planificadas, 1));
}

public sealed record UsuarioDto(
    Guid Id,
    string Nombre,
    string Apellido,
    string Email,
    string? Telefono,
    IReadOnlyList<RolUsuario> Roles,
    bool Activo,
    bool DebeCambiarPassword,
    DateTime FechaAlta,
    DateTime? FechaUltimoLogin,
    PersonaRefDto? Profe,
    PersonaRefDto? CreadoPor,
    PlanResumenDto? Plan,
    UltimoPesajeDto? UltimoPesaje,
    AdherenciaDto? Adherencia7d,
    int? CantidadAlumnos);

/// <summary>Plan asignado en el alta de un alumno o en una asignación.</summary>
public sealed record PlanAsignadoDto(Guid AlumnoId, Guid PlanId, Guid? PlanAnteriorId);

public sealed record AltaUsuarioDto(UsuarioDto Usuario, string PasswordTemporal, PlanAsignadoDto? Plan);

public sealed record PasswordTemporalDto(string PasswordTemporal);
