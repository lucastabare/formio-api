using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

public sealed class SesionEntrenamiento : EntidadDeUsuario
{
    private readonly List<SerieEntrenamiento> _series = [];

    private SesionEntrenamiento()
    {
    }

    public DateOnly Fecha { get; private set; }

    public Guid RutinaId { get; private set; }

    public string CodigoRutina { get; private set; } = string.Empty;

    public int Semana { get; private set; }

    public DateTime FechaHoraInicio { get; private set; }

    public DateTime? FechaHoraFin { get; private set; }

    public EstadoSesion Estado { get; private set; }

    public string? Nota { get; private set; }

    public IReadOnlyList<SerieEntrenamiento> Series => _series;

    public int? DuracionMin => FechaHoraFin is null ? null : (int)Math.Round((FechaHoraFin.Value - FechaHoraInicio).TotalMinutes);

    public static SesionEntrenamiento Iniciar(DateOnly fecha, RutinaPlan rutina, int semana, DateTime ahora) => new()
    {
        Fecha = fecha,
        RutinaId = rutina.Id,
        CodigoRutina = rutina.Codigo,
        Semana = semana,
        FechaHoraInicio = ahora,
        Estado = EstadoSesion.EnCurso
    };

    public Result<SerieEntrenamiento> RegistrarSerie(RutinaEjercicio ejercicio, decimal? pesoKg, int? reps, int? duracionSeg, DateTime ahora)
    {
        if (Estado != EstadoSesion.EnCurso)
        {
            return Error.Conflicto(CodigosError.SesionNoEnCurso, "La sesión ya no está en curso.");
        }

        if (ejercicio.RutinaId != RutinaId)
        {
            return Error.Validacion(CodigosError.EjercicioFueraDeRutina, "El ejercicio no es de la rutina de esta sesión.");
        }

        var numero = _series.Count(s => s.RutinaEjercicioId == ejercicio.Id) + 1;
        var serie = SerieEntrenamiento.Crear(Id, ejercicio, numero, pesoKg, reps, duracionSeg, ahora);
        _series.Add(serie);
        return serie;
    }

    public Result Finalizar(string? nota, DateTime ahora)
    {
        if (Estado != EstadoSesion.EnCurso)
        {
            return Error.Conflicto(CodigosError.SesionNoEnCurso, "La sesión ya no está en curso.");
        }

        if (_series.Count == 0)
        {
            return Error.Conflicto(CodigosError.SesionSinSeries, "Cargá al menos una serie antes de finalizar.");
        }

        Estado = EstadoSesion.Completada;
        FechaHoraFin = ahora;
        Nota = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        Publicar(new EntrenamientoCompletadoEvent(Id, Fecha));
        return Result.Exito();
    }
}

public sealed class SerieEntrenamiento : Entidad
{
    private SerieEntrenamiento()
    {
    }

    public Guid SesionId { get; private set; }

    public Guid RutinaEjercicioId { get; private set; }

    public string Clave { get; private set; } = string.Empty;

    public Guid? EjercicioId { get; private set; }

    public int NumeroSerie { get; private set; }

    public decimal? PesoKg { get; private set; }

    public int? Reps { get; private set; }

    public int? DuracionSeg { get; private set; }

    public DateTime FechaHora { get; private set; }

    /// <summary>
    /// Corrige el ejercicio del catálogo de una serie ya registrada (cuando su puesto del plan se re-vincula), para que
    /// cuente en el historial por ejercicio. Devuelve false si ya apuntaba a ese.
    /// </summary>
    public bool VincularEjercicio(Guid ejercicioId)
    {
        if (EjercicioId == ejercicioId)
        {
            return false;
        }

        EjercicioId = ejercicioId;
        return true;
    }

    internal static SerieEntrenamiento Crear(Guid sesionId, RutinaEjercicio ejercicio, int numero, decimal? pesoKg, int? reps, int? duracionSeg, DateTime ahora) => new()
    {
        SesionId = sesionId,
        RutinaEjercicioId = ejercicio.Id,
        Clave = ejercicio.Clave,
        EjercicioId = ejercicio.EjercicioId,
        NumeroSerie = numero,
        PesoKg = pesoKg,
        Reps = reps,
        DuracionSeg = duracionSeg,
        FechaHora = ahora
    };
}
