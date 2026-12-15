using Formio.Domain.Calculos;
using Formio.Domain.Enums;

namespace Formio.Application.Funcionalidades.Perfil;

public sealed record CalculadosPerfilDto(
    decimal? PesoActualKg,
    decimal? PesoInicialKg,
    decimal? PesoMinimoKg,
    decimal? Imc,
    string? CategoriaImc,
    int? TmbKcal,
    int? TdeeKcal,
    int? KcalObjetivo,
    int? ProteinaObjetivoG,
    decimal? PorcentajeGrasa,
    decimal? KgBajados,
    decimal? KgParaObjetivo,
    decimal? ProgresoObjetivoPct,
    DateTime? FechaCalculo);

public sealed record PerfilDto(
    Guid Id,
    int? Edad,
    Sexo? Sexo,
    decimal? AlturaCm,
    NivelActividad NivelActividad,
    decimal? PesoObjetivoKg,
    decimal RitmoObjetivoKgSemana,
    IReadOnlyList<DiaSemana> DiasGym,
    TimeOnly HoraGym,
    DiaSemana? DiaCardio,
    TimeOnly HoraLimitePeso,
    TimeOnly HoraRecordatorioComidas,
    bool Completo,
    CalculadosPerfilDto Calculados);

public sealed class PerfilFila
{
    public Guid Id { get; init; }
    public int? Edad { get; init; }
    public int? Sexo { get; init; }
    public decimal? AlturaCm { get; init; }
    public int NivelActividad { get; init; }
    public decimal? PesoObjetivoKg { get; init; }
    public decimal RitmoObjetivoKgSemana { get; init; }
    public string DiasGymTexto { get; init; } = string.Empty;
    public TimeOnly HoraGym { get; init; }
    public int? DiaCardio { get; init; }
    public TimeOnly HoraLimitePeso { get; init; }
    public TimeOnly HoraRecordatorioComidas { get; init; }
    public decimal? PesoActualKg { get; init; }
    public decimal? PesoInicialKg { get; init; }
    public decimal? PesoMinimoKg { get; init; }
    public decimal? Imc { get; init; }
    public int? TmbKcal { get; init; }
    public int? TdeeKcal { get; init; }
    public int? KcalObjetivo { get; init; }
    public int? ProteinaObjetivoG { get; init; }
    public decimal? PorcentajeGrasa { get; init; }
    public decimal? KgBajados { get; init; }
    public decimal? KgParaObjetivo { get; init; }
    public decimal? ProgresoObjetivoPct { get; init; }
    public DateTime? FechaCalculo { get; init; }

    public const string Sql = """
        SELECT `Id`, `Edad`, `Sexo`, `AlturaCm`, `NivelActividad`, `PesoObjetivoKg`, `RitmoObjetivoKgSemana`,
               `DiasGymTexto`, `HoraGym`, `DiaCardio`, `HoraLimitePeso`, `HoraRecordatorioComidas`,
               `PesoActualKg`, `PesoInicialKg`, `PesoMinimoKg`, `Imc`, `TmbKcal`, `TdeeKcal`, `KcalObjetivo`,
               `ProteinaObjetivoG`, `PorcentajeGrasa`, `KgBajados`, `KgParaObjetivo`, `ProgresoObjetivoPct`, `FechaCalculo`
        FROM `Perfiles`
        ORDER BY `Id`
        LIMIT 1
        """;

    public PerfilDto ADto() => new(
        Id,
        Edad,
        (Sexo?)Sexo,
        AlturaCm,
        (NivelActividad)NivelActividad,
        PesoObjetivoKg,
        RitmoObjetivoKgSemana,
        Domain.Entidades.Perfil.Deserializar(DiasGymTexto).Select(d => d.ADiaSemana()).ToList(),
        HoraGym,
        DiaCardio is null ? null : ((DayOfWeek)DiaCardio.Value).ADiaSemana(),
        HoraLimitePeso,
        HoraRecordatorioComidas,
        Edad is not null && Sexo is not null && AlturaCm is not null,
        new CalculadosPerfilDto(
            PesoActualKg, PesoInicialKg, PesoMinimoKg, Imc,
            Imc is null ? null : CalculadoraMetabolica.CategoriaImc(Imc.Value),
            TmbKcal, TdeeKcal, KcalObjetivo, ProteinaObjetivoG, PorcentajeGrasa,
            KgBajados, KgParaObjetivo, ProgresoObjetivoPct, FechaCalculo));
}
