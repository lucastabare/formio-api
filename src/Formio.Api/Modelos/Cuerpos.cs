namespace Formio.Api.Modelos;

public sealed record RegistrarSerieCuerpo(Guid RutinaEjercicioId, decimal? PesoKg, int? Reps, int? DuracionSeg);

public sealed record FinalizarEntrenamientoCuerpo(string? Nota);

public sealed record ModificarPesoCuerpo(DateTime? FechaHora, decimal PesoKg, string? Nota);

public sealed record ActualizarUsuarioCuerpo(string Nombre, string Apellido, string Email, string? Telefono);

public sealed record ReasignarProfeCuerpo(Guid ProfeId);

public sealed record EjercicioCuerpo(
    string Nombre,
    string? GrupoMuscular,
    IReadOnlyList<string>? MusculosSecundarios,
    string? Equipamiento,
    string? Instrucciones);

public sealed record PlantillaCuerpo(
    string Nombre,
    string? Descripcion,
    Formio.Domain.Enums.ObjetivoPlantilla Objetivo,
    Formio.Domain.Enums.NivelPlantilla Nivel,
    bool? Global,
    Guid? PropietarioId,
    IReadOnlyList<Formio.Domain.Gimnasio.SemanaArbol> Semanas);

public sealed record DuplicarPlantillaCuerpo(string? Nombre);

public sealed record DuplicarSemanaCuerpo(int? DespuesDe);

public sealed record AsignarPlantillaCuerpo(IReadOnlyList<Guid> AlumnoIds, DateOnly FechaInicio);

public sealed record PlanAlumnoCuerpo(string? Nombre, DateOnly? FechaInicio, IReadOnlyList<Formio.Domain.Gimnasio.SemanaArbol> Semanas);

public sealed record NotaCuerpo(string Texto);
