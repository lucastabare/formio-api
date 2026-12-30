using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.Entidades;

/// <summary>Día del plan ya resuelto: tipo, rutina (si toca) y semana vigente (0 antes del inicio).</summary>
public sealed record DiaResuelto(TipoDia Tipo, RutinaPlan? Rutina, int Semana);

/// <summary>
/// Plan de entrenamiento de un alumno. <see cref="OrigenPlan.Generado"/>: el generador automático (rutinas A/B/Cardio
/// que progresan por fase). <see cref="OrigenPlan.Asignado"/>: copia (snapshot) de una plantilla por semanas, con
/// rutinas y prescripción explícitas por semana. Un solo plan activo por alumno; los cerrados quedan en el historial.
/// </summary>
public sealed class PlanEntrenamiento : EntidadDeUsuario
{
    public const string NombreGenerado = "Plan automático";

    private readonly List<RutinaPlan> _rutinas = [];

    private PlanEntrenamiento()
    {
    }

    public DateOnly FechaInicio { get; private set; }

    public bool Activo { get; private set; }

    public string Descripcion { get; private set; } = string.Empty;

    public DateTime FechaCreacion { get; private set; }

    public OrigenPlan Origen { get; private set; } = OrigenPlan.Generado;

    /// <summary>Plantilla de la que se copió (null si es generado o si la plantilla se eliminó).</summary>
    public Guid? PlantillaId { get; private set; }

    public string? Nombre { get; private set; }

    /// <summary>Semanas del plan asignado (null en el generado, que no termina).</summary>
    public int? CantidadSemanas { get; private set; }

    public Guid? AsignadoPorId { get; private set; }

    /// <summary>Día en que se cerró (al asignar otro plan o generar uno nuevo).</summary>
    public DateOnly? FechaFin { get; private set; }

    public DateTime? FechaModificacion { get; private set; }

    public IReadOnlyList<RutinaPlan> Rutinas => _rutinas;

    public bool EsAsignado => Origen == OrigenPlan.Asignado;

    public string NombreVisible => Nombre ?? NombreGenerado;

    public static PlanEntrenamiento Generar(
        DateOnly fechaInicio,
        IReadOnlyList<RutinaPlantilla> plantilla,
        Func<PuestoPlantilla, Guid?> resolverEjercicio,
        DateTime ahora)
    {
        var plan = new PlanEntrenamiento
        {
            FechaInicio = fechaInicio,
            Activo = true,
            Descripcion = PlantillaPlanPrincipiante.Descripcion,
            FechaCreacion = ahora
        };

        for (var i = 0; i < plantilla.Count; i++)
        {
            plan._rutinas.Add(RutinaPlan.Crear(plan.Id, plantilla[i], i + 1, resolverEjercicio));
        }

        return plan;
    }

    /// <summary>Copia el árbol de una plantilla al plan del alumno. Editar la plantilla después no cambia este plan.</summary>
    public static PlanEntrenamiento Asignar(
        Guid alumnoId,
        Guid? plantillaId,
        string nombre,
        string? descripcion,
        IReadOnlyList<SemanaArbol> semanas,
        DateOnly fechaInicio,
        Guid asignadoPorId,
        Func<Guid, string> nombreEjercicio,
        DateTime ahora)
    {
        var plan = new PlanEntrenamiento
        {
            FechaInicio = fechaInicio,
            Activo = true,
            Descripcion = string.IsNullOrWhiteSpace(descripcion) ? string.Empty : Recortar(descripcion.Trim(), 500),
            FechaCreacion = ahora,
            Origen = OrigenPlan.Asignado,
            PlantillaId = plantillaId,
            Nombre = Recortar(nombre.Trim(), 100),
            AsignadoPorId = asignadoPorId
        };
        plan.AsignarUsuario(alumnoId);
        plan.ReemplazarArbol(semanas, nombreEjercicio, _ => false, ahora);
        plan.FechaModificacion = null;
        return plan;
    }

    public void Desactivar() => Activo = false;

    /// <summary>Cierra el plan (pasa al historial) con la fecha de fin.</summary>
    public void Cerrar(DateOnly fecha)
    {
        Activo = false;
        FechaFin ??= fecha;
    }

    public void DesvincularPlantilla() => PlantillaId = null;

    /// <summary>
    /// Reemplaza el árbol de un plan asignado conservando los ids que vienen (rutinas y ejercicios existentes se
    /// actualizan en el lugar). Una rutina que ya no está se borra, salvo que tenga sesiones: ahí se archiva (deja de
    /// aparecer pero sus sesiones siguen apuntando a ella).
    /// </summary>
    public void ReemplazarArbol(
        IReadOnlyList<SemanaArbol> semanas, Func<Guid, string> nombreEjercicio, Func<Guid, bool> rutinaConSesiones, DateTime ahora)
    {
        if (!EsAsignado)
        {
            throw new InvalidOperationException("Solo se edita el árbol de un plan asignado.");
        }

        var existentes = _rutinas.Where(r => !r.Archivada).ToDictionary(r => r.Id);
        var usados = new HashSet<Guid>();
        for (var s = 0; s < semanas.Count; s++)
        {
            var rutinas = semanas[s].Rutinas;
            for (var r = 0; r < rutinas.Count; r++)
            {
                var arbol = rutinas[r];
                if (arbol.Id is { } id && existentes.TryGetValue(id, out var rutina) && usados.Add(id))
                {
                    rutina.Actualizar(s + 1, r + 1, arbol, nombreEjercicio);
                }
                else
                {
                    _rutinas.Add(RutinaPlan.CrearAsignada(Id, s + 1, r + 1, arbol, nombreEjercicio));
                }
            }
        }

        foreach (var sobrante in existentes.Values.Where(r => !usados.Contains(r.Id)).ToList())
        {
            if (rutinaConSesiones(sobrante.Id))
            {
                sobrante.Archivar();
            }
            else
            {
                _rutinas.Remove(sobrante);
            }
        }

        CantidadSemanas = semanas.Count;
        FechaModificacion = ahora;
    }

    /// <summary>Árbol del plan asignado (sin las rutinas archivadas), con los ids para editarlo.</summary>
    public IReadOnlyList<SemanaArbol> Arbol()
    {
        var semanas = CantidadSemanas ?? 0;
        return Enumerable.Range(1, semanas)
            .Select(n => new SemanaArbol(RutinasDeSemana(n).Select(r => r.Arbol()).ToList()))
            .ToList();
    }

    /// <summary>Cambia la fecha de inicio de un plan asignado (corre la semana vigente).</summary>
    public void Reprogramar(DateOnly fechaInicio, DateTime ahora)
    {
        FechaInicio = fechaInicio;
        FechaModificacion = ahora;
    }

    public void Renombrar(string nombre, DateTime ahora)
    {
        Nombre = Recortar(nombre.Trim(), 100);
        FechaModificacion = ahora;
    }

    /// <summary>Semana contada desde la fecha de inicio (0 antes del inicio), sin tope.</summary>
    public int SemanaDesdeInicio(DateOnly fecha) => ProgresionPlan.Semana(FechaInicio, fecha);

    /// <summary>
    /// Semana que se entrena en <paramref name="fecha"/>: 0 antes del inicio; en un plan asignado, después de la
    /// última semana se repite la última.
    /// </summary>
    public int SemanaVigente(DateOnly fecha)
    {
        var semana = SemanaDesdeInicio(fecha);
        return EsAsignado && CantidadSemanas is { } total ? Math.Min(semana, total) : semana;
    }

    /// <summary>Plan asignado que ya pasó su última semana (se sigue repitiendo la última).</summary>
    public bool EstaTerminado(DateOnly fecha) => EsAsignado && CantidadSemanas is { } total && SemanaDesdeInicio(fecha) > total;

    /// <summary>Rutinas visibles de una semana: en el generado, todas; en el asignado, las de esa semana.</summary>
    public IReadOnlyList<RutinaPlan> RutinasDeSemana(int semana) => EsAsignado
        ? _rutinas.Where(r => !r.Archivada && r.Semana == semana).OrderBy(r => r.Orden).ToList()
        : _rutinas.OrderBy(r => r.Orden).ToList();

    public RutinaPlan? Rutina(string codigo) =>
        _rutinas.FirstOrDefault(r => !r.Archivada && string.Equals(r.Codigo, codigo, StringComparison.OrdinalIgnoreCase));

    /// <summary>Rutina por código (A, B, Cardio…) en la semana vigente de <paramref name="fecha"/>.</summary>
    public RutinaPlan? Rutina(string codigo, DateOnly fecha) => EsAsignado
        ? RutinasDeSemana(Math.Max(SemanaVigente(fecha), 1))
            .FirstOrDefault(r => string.Equals(r.Codigo, codigo, StringComparison.OrdinalIgnoreCase))
        : Rutina(codigo);

    public DiaResuelto ResolverDia(DateOnly fecha, IReadOnlyCollection<DayOfWeek> diasGym, DayOfWeek? diaCardio)
    {
        if (!EsAsignado)
        {
            var dia = CalendarioPlan.Resolver(fecha, FechaInicio, diasGym, diaCardio);
            var rutina = dia.CodigoRutina is null ? null : Rutina(dia.CodigoRutina);
            return new DiaResuelto(rutina is null ? TipoDia.Descanso : dia.Tipo, rutina, dia.Semana);
        }

        var semana = SemanaVigente(fecha);
        if (semana == 0)
        {
            return new DiaResuelto(TipoDia.Descanso, null, 0);
        }

        var asignada = Agenda(semana, diasGym).GetValueOrDefault(fecha.DayOfWeek);
        return new DiaResuelto(asignada?.TipoDia ?? TipoDia.Descanso, asignada, semana);
    }

    public bool EsDiaDeEntrenamiento(DateOnly fecha, IReadOnlyCollection<DayOfWeek> diasGym, DayOfWeek? diaCardio) =>
        ResolverDia(fecha, diasGym, diaCardio).Tipo != TipoDia.Descanso;

    /// <summary>
    /// Día de la semana de cada rutina de un plan asignado: la que tiene día sugerido va ese día (si dos piden el
    /// mismo, gana la primera); las demás, en orden, ocupan los días de gym del perfil que quedaron libres. Si no
    /// alcanzan los días, la rutina no se agenda (se puede entrenar igual eligiéndola).
    /// </summary>
    public IReadOnlyDictionary<DayOfWeek, RutinaPlan> Agenda(int semana, IReadOnlyCollection<DayOfWeek> diasGym)
    {
        var agenda = new Dictionary<DayOfWeek, RutinaPlan>();
        var sinDia = new List<RutinaPlan>();
        foreach (var rutina in RutinasDeSemana(semana))
        {
            if (rutina.DiaSugerido is { } dia && !agenda.ContainsKey(dia))
            {
                agenda[dia] = rutina;
            }
            else
            {
                sinDia.Add(rutina);
            }
        }

        var libres = diasGym.Distinct().OrderBy(d => ((int)d + 6) % 7).Where(d => !agenda.ContainsKey(d)).ToList();
        for (var i = 0; i < sinDia.Count && i < libres.Count; i++)
        {
            agenda[libres[i]] = sinDia[i];
        }

        return agenda;
    }

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..largo];
}

public sealed class RutinaPlan : Entidad
{
    private readonly List<RutinaEjercicio> _ejercicios = [];

    private RutinaPlan()
    {
    }

    public Guid PlanId { get; private set; }

    public string Codigo { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public int Orden { get; private set; }

    /// <summary>Semana del plan asignado (1..N); null en el generado, donde las rutinas valen para todas.</summary>
    public int? Semana { get; private set; }

    public DayOfWeek? DiaSugerido { get; private set; }

    /// <summary>Se sacó del plan pero tiene sesiones: no se muestra ni se agenda.</summary>
    public bool Archivada { get; private set; }

    public IReadOnlyList<RutinaEjercicio> Ejercicios => _ejercicios;

    public TipoDia TipoDia =>
        Codigo == PlantillaPlanPrincipiante.CodigoCardio
        || (_ejercicios.Count > 0 && _ejercicios.All(e => e.Tipo == TipoEjercicioPlan.Cardio))
            ? TipoDia.Cardio
            : TipoDia.Fuerza;

    internal static RutinaPlan Crear(Guid planId, RutinaPlantilla plantilla, int orden, Func<PuestoPlantilla, Guid?> resolver)
    {
        var rutina = new RutinaPlan { PlanId = planId, Codigo = plantilla.Codigo, Nombre = plantilla.Nombre, Orden = orden };
        for (var i = 0; i < plantilla.Puestos.Count; i++)
        {
            var puesto = plantilla.Puestos[i];
            rutina._ejercicios.Add(RutinaEjercicio.Crear(rutina.Id, puesto, i + 1, resolver(puesto)));
        }

        return rutina;
    }

    internal static RutinaPlan CrearAsignada(Guid planId, int semana, int orden, RutinaArbol arbol, Func<Guid, string> nombreEjercicio)
    {
        var rutina = new RutinaPlan { PlanId = planId };
        rutina.Actualizar(semana, orden, arbol, nombreEjercicio);
        return rutina;
    }

    internal void Actualizar(int semana, int orden, RutinaArbol arbol, Func<Guid, string> nombreEjercicio)
    {
        Semana = semana;
        Orden = orden;
        Codigo = arbol.Letra.Trim().ToUpperInvariant();
        Nombre = arbol.Nombre.Trim();
        DiaSugerido = arbol.DiaSugerido?.ADayOfWeek();

        var existentes = _ejercicios.ToDictionary(e => e.Id);
        var usados = new HashSet<Guid>();
        for (var i = 0; i < arbol.Ejercicios.Count; i++)
        {
            var ejercicio = arbol.Ejercicios[i];
            if (ejercicio.Id is { } id && existentes.TryGetValue(id, out var existente) && usados.Add(id))
            {
                existente.Asignar(i + 1, ejercicio, nombreEjercicio(ejercicio.EjercicioId));
            }
            else
            {
                _ejercicios.Add(RutinaEjercicio.CrearAsignado(Id, i + 1, ejercicio, nombreEjercicio(ejercicio.EjercicioId)));
            }
        }

        foreach (var sobrante in existentes.Values.Where(e => !usados.Contains(e.Id)).ToList())
        {
            _ejercicios.Remove(sobrante);
        }
    }

    internal void Archivar() => Archivada = true;

    public RutinaArbol Arbol() => new(
        Id, Codigo, Nombre, DiaSugerido?.ADiaSemana(),
        _ejercicios.OrderBy(e => e.Orden).Select(e => e.Arbol()).ToList());
}

public sealed class RutinaEjercicio : Entidad
{
    private RutinaEjercicio()
    {
    }

    public Guid RutinaId { get; private set; }

    public string Clave { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public Guid? EjercicioId { get; private set; }

    public TipoEjercicioPlan Tipo { get; private set; }

    public int Orden { get; private set; }

    public decimal IncrementoKg { get; private set; }

    public int? DuracionMinBase { get; private set; }

    public bool EsCalentamiento { get; private set; }

    public string? Notas { get; private set; }

    // Prescripción explícita (planes asignados). En el generado son null y se usa ProgresionPlan.

    public int? Series { get; private set; }

    public int? RepsMin { get; private set; }

    public int? RepsMax { get; private set; }

    public int? DuracionMin { get; private set; }

    public int? DuracionSeg { get; private set; }

    public int? DescansoSeg { get; private set; }

    public string? Indicacion { get; private set; }

    public Prescripcion Prescribir(int semana) => Series is { } series
        ? new Prescripcion(
            series, RepsMin, RepsMax, DuracionSeg, DuracionMin, DescansoSeg ?? 0,
            Tipo == TipoEjercicioPlan.Fuerza && RepsMax is not null, Indicacion ?? string.Empty)
        : ProgresionPlan.Prescribir(Tipo, semana, DuracionMinBase, EsCalentamiento);

    /// <summary>Vincula el puesto con un ejercicio del catálogo. Devuelve false si ya apuntaba a ese.</summary>
    public bool VincularEjercicio(Guid ejercicioId)
    {
        if (EjercicioId == ejercicioId)
        {
            return false;
        }

        EjercicioId = ejercicioId;
        return true;
    }

    internal static RutinaEjercicio Crear(Guid rutinaId, PuestoPlantilla puesto, int orden, Guid? ejercicioId) => new()
    {
        RutinaId = rutinaId,
        Clave = puesto.Clave,
        Nombre = puesto.Nombre,
        EjercicioId = ejercicioId,
        Tipo = puesto.Tipo,
        Orden = orden,
        IncrementoKg = puesto.IncrementoKg,
        DuracionMinBase = puesto.DuracionMinBase,
        EsCalentamiento = puesto.EsCalentamiento,
        Notas = puesto.Notas
    };

    internal static RutinaEjercicio CrearAsignado(Guid rutinaId, int orden, EjercicioArbol arbol, string nombre)
    {
        var ejercicio = new RutinaEjercicio { RutinaId = rutinaId, IncrementoKg = 2.5m };
        ejercicio.Asignar(orden, arbol, nombre);
        return ejercicio;
    }

    /// <summary>Clave de un puesto asignado: el id del ejercicio (el historial y el peso sugerido siguen al ejercicio).</summary>
    public static string ClaveDe(Guid ejercicioId) => ejercicioId.ToString("N");

    internal void Asignar(int orden, EjercicioArbol arbol, string nombre)
    {
        Orden = orden;
        EjercicioId = arbol.EjercicioId;
        Clave = ClaveDe(arbol.EjercicioId);
        Nombre = nombre.Length <= 120 ? nombre : nombre[..120];
        Tipo = arbol.Tipo;
        Series = arbol.Series;
        RepsMin = arbol.RepsMin;
        RepsMax = arbol.RepsMax;
        DuracionMin = arbol.DuracionMin;
        DuracionSeg = arbol.DuracionSeg;
        DescansoSeg = arbol.DescansoSeg;
        Indicacion = string.IsNullOrWhiteSpace(arbol.Indicacion) ? null : arbol.Indicacion.Trim();
    }

    public EjercicioArbol Arbol() => new(
        Id, EjercicioId ?? Guid.Empty, Series ?? 1, RepsMin, RepsMax, DuracionMin, DuracionSeg, DescansoSeg ?? 0, Indicacion);
}
