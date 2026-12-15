namespace Formio.Api.Modelos;

public sealed record RegistrarSerieCuerpo(Guid RutinaEjercicioId, decimal? PesoKg, int? Reps, int? DuracionSeg);

public sealed record FinalizarEntrenamientoCuerpo(string? Nota);

public sealed record ModificarPesoCuerpo(DateTime? FechaHora, decimal PesoKg, string? Nota);
