using Formio.Domain.Comunes;

namespace Formio.Application.Comunes.Interfaces;

// Contrato con taller-ya-ia (docs.md, sección 10). Se serializa en camelCase y sin los campos nulos.

public sealed record MensajeHistorialIa(string Rol, string Texto);

public sealed record AlimentoNoConsumidoIa(string Nombre, IReadOnlyList<string> Excepciones);

public sealed record PerfilCoachIa(
    int? Edad,
    string? Sexo,
    decimal? AlturaCm,
    string NivelActividad,
    decimal? PesoObjetivoKg,
    decimal RitmoObjetivoKgSemana,
    decimal? Imc,
    int? TmbKcal,
    int? TdeeKcal,
    int? KcalObjetivo,
    int? ProteinaObjetivoG,
    decimal? PorcentajeGrasa);

public sealed record PesoCoachIa(decimal? ActualKg, decimal? InicialKg, decimal? TendenciaSemanalKg, decimal? KgBajados);

public sealed record HoyCoachIa(decimal KcalConsumidas, int? KcalObjetivo, decimal ProteinaG, int? ProteinaObjetivoG, IReadOnlyList<string> Comidas);

public sealed record RutinaHoyCoachIa(string TipoDia, string? Codigo, string? Nombre, int Semana, IReadOnlyList<string> Ejercicios, bool Completada);

public sealed record RachaCoachIa(int Actual, int Mejor);

public sealed record ContextoCoachIa(
    DateOnly Fecha,
    PerfilCoachIa? Perfil,
    IReadOnlyList<AlimentoNoConsumidoIa> AlimentosNoConsumidos,
    PesoCoachIa Peso,
    HoyCoachIa Hoy,
    RutinaHoyCoachIa RutinaHoy,
    RachaCoachIa Racha);

public sealed record SolicitudCoachIa(string Mensaje, IReadOnlyList<MensajeHistorialIa> Historial, ContextoCoachIa Contexto);

public sealed record IngredienteIa(string Nombre, string? Cantidad);

/// <summary>Receta opcional del coach: <c>kcalAprox</c> entero y <c>proteinaAprox</c> en gramos, ambos por porción.</summary>
public sealed record RecetaIa(string Nombre, IReadOnlyList<IngredienteIa> Ingredientes, IReadOnlyList<string> Pasos, int? KcalAprox, decimal? ProteinaAprox);

public sealed record RespuestaCoachIa(string Respuesta, RecetaIa? Receta);

public sealed record ItemEstimadoIa(string Descripcion, decimal Gramos, decimal Kcal, decimal ProteinaG, decimal CarbohidratosG, decimal GrasaG);

public interface IClienteIa
{
    bool EstaConfigurado { get; }

    /// <summary>POST /v1/formio/coach.</summary>
    Task<Result<RespuestaCoachIa>> ConversarAsync(SolicitudCoachIa solicitud, CancellationToken ct);

    /// <summary>POST /v1/formio/comidas/estimar.</summary>
    Task<Result<IReadOnlyList<ItemEstimadoIa>>> EstimarComidaAsync(string texto, IReadOnlyList<AlimentoNoConsumidoIa> noConsumidos, CancellationToken ct);

    /// <summary>POST /v1/formio/traducir (es-AR). Devuelve una traducción por texto, en el mismo orden.</summary>
    Task<Result<IReadOnlyList<string>>> TraducirAsync(IReadOnlyList<string> textos, CancellationToken ct);
}
