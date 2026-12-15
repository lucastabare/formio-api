using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

public sealed record DatosPerfil(
    int Edad,
    Sexo Sexo,
    decimal AlturaCm,
    NivelActividad NivelActividad,
    decimal? PesoObjetivoKg,
    decimal RitmoObjetivoKgSemana,
    IReadOnlyCollection<DayOfWeek> DiasGym,
    TimeOnly HoraGym,
    DayOfWeek? DiaCardio,
    TimeOnly HoraLimitePeso);

public sealed class Perfil : Entidad
{
    public static readonly TimeOnly HoraLimitePesoDefault = new(10, 0);
    public static readonly TimeOnly HoraGymDefault = new(19, 0);
    public static readonly TimeOnly HoraRecordatorioComidasDefault = new(21, 0);

    private Perfil()
    {
    }

    public Guid UsuarioId { get; private set; }

    public int? Edad { get; private set; }

    public Sexo? Sexo { get; private set; }

    public decimal? AlturaCm { get; private set; }

    public NivelActividad NivelActividad { get; private set; } = NivelActividad.Ligero;

    public decimal? PesoObjetivoKg { get; private set; }

    public decimal RitmoObjetivoKgSemana { get; private set; } = 0.5m;

    public string DiasGymTexto { get; private set; } = Serializar([DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday]);

    public TimeOnly HoraGym { get; private set; } = HoraGymDefault;

    public DayOfWeek? DiaCardio { get; private set; } = DayOfWeek.Saturday;

    public TimeOnly HoraLimitePeso { get; private set; } = HoraLimitePesoDefault;

    public TimeOnly HoraRecordatorioComidas { get; private set; } = HoraRecordatorioComidasDefault;

    public decimal? PesoActualKg { get; private set; }

    public decimal? PesoInicialKg { get; private set; }

    public decimal? PesoMinimoKg { get; private set; }

    public decimal? Imc { get; private set; }

    public int? TmbKcal { get; private set; }

    public int? TdeeKcal { get; private set; }

    public int? KcalObjetivo { get; private set; }

    public int? ProteinaObjetivoG { get; private set; }

    public decimal? PorcentajeGrasa { get; private set; }

    public decimal? KgBajados { get; private set; }

    public decimal? KgParaObjetivo { get; private set; }

    public decimal? ProgresoObjetivoPct { get; private set; }

    public DateTime? FechaCalculo { get; private set; }

    public IReadOnlyList<DayOfWeek> DiasGym => Deserializar(DiasGymTexto);

    public bool EstaCompleto => Edad is not null && Sexo is not null && AlturaCm is not null;

    public static Perfil Crear(Guid usuarioId) => new() { UsuarioId = usuarioId };

    public void Actualizar(DatosPerfil datos)
    {
        Edad = datos.Edad;
        Sexo = datos.Sexo;
        AlturaCm = datos.AlturaCm;
        NivelActividad = datos.NivelActividad;
        PesoObjetivoKg = datos.PesoObjetivoKg;
        RitmoObjetivoKgSemana = datos.RitmoObjetivoKgSemana;
        DiasGymTexto = Serializar(datos.DiasGym);
        HoraGym = datos.HoraGym;
        DiaCardio = datos.DiaCardio;
        HoraLimitePeso = datos.HoraLimitePeso;
        Publicar(new PerfilActualizadoEvent(Id));
    }

    public void ActualizarPesos(decimal? actualKg, decimal? inicialKg, decimal? minimoKg, DateTime ahora)
    {
        PesoActualKg = actualKg;
        PesoInicialKg = inicialKg;
        PesoMinimoKg = minimoKg;
        Recalcular(ahora);
    }

    public void AplicarPorcentajeGrasa(decimal? porcentaje) => PorcentajeGrasa = porcentaje;

    public void Recalcular(DateTime ahora)
    {
        var progreso = AnalizadorPesos.Progreso(PesoInicialKg, PesoActualKg, PesoObjetivoKg);
        KgBajados = progreso.KgBajados;
        KgParaObjetivo = progreso.KgParaObjetivo;
        ProgresoObjetivoPct = progreso.ProgresoPct;

        if (EstaCompleto && PesoActualKg is not null)
        {
            var metricas = CalculadoraMetabolica.Calcular(new DatosMetabolicos(
                Sexo!.Value, Edad!.Value, AlturaCm!.Value, PesoActualKg.Value,
                NivelActividad, PesoObjetivoKg, RitmoObjetivoKgSemana));

            Imc = metricas.Imc;
            TmbKcal = metricas.TmbKcal;
            TdeeKcal = metricas.TdeeKcal;
            KcalObjetivo = metricas.KcalObjetivo;
            ProteinaObjetivoG = metricas.ProteinaObjetivoG;
        }
        else
        {
            Imc = AlturaCm is not null && PesoActualKg is not null
                ? CalculadoraMetabolica.Imc(PesoActualKg.Value, AlturaCm.Value)
                : null;
            TmbKcal = null;
            TdeeKcal = null;
            KcalObjetivo = null;
            ProteinaObjetivoG = null;
        }

        FechaCalculo = ahora;
    }

    public static string Serializar(IEnumerable<DayOfWeek> dias) =>
        string.Join(',', dias.Distinct().OrderBy(d => ((int)d + 6) % 7).Select(d => (int)d));

    public static IReadOnlyList<DayOfWeek> Deserializar(string texto) =>
        string.IsNullOrWhiteSpace(texto)
            ? []
            : texto.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => (DayOfWeek)int.Parse(t)).ToList();
}
