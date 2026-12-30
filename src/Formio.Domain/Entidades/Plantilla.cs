using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.Entidades;

public sealed record DatosPlantilla(string Nombre, string? Descripcion, ObjetivoPlantilla Objetivo, NivelPlantilla Nivel);

/// <summary>
/// Plantilla de entrenamiento por semanas que arma un profe (propia) o el admin (global, visible para todos los profes).
/// Se asigna a alumnos copiando el árbol a su plan: editarla después no cambia los planes asignados.
/// </summary>
public sealed class Plantilla : Entidad
{
    private readonly List<PlantillaSemana> _semanas = [];

    private Plantilla()
    {
    }

    public string Nombre { get; private set; } = string.Empty;

    public string? Descripcion { get; private set; }

    public ObjetivoPlantilla Objetivo { get; private set; }

    public NivelPlantilla Nivel { get; private set; }

    public bool Global { get; private set; }

    /// <summary>Profe dueño (null si es global).</summary>
    public Guid? PropietarioId { get; private set; }

    public Guid CreadoPorId { get; private set; }

    public DateTime FechaCreacion { get; private set; }

    public DateTime FechaModificacion { get; private set; }

    public IReadOnlyList<PlantillaSemana> Semanas => _semanas;

    public static Plantilla Crear(DatosPlantilla datos, Guid? propietarioId, Guid creadoPorId, IReadOnlyList<SemanaArbol> semanas, DateTime ahora)
    {
        var plantilla = new Plantilla { CreadoPorId = creadoPorId, FechaCreacion = ahora };
        plantilla.Actualizar(datos, propietarioId, semanas, ahora);
        return plantilla;
    }

    /// <summary>Reemplaza datos y árbol completo (guardado atómico).</summary>
    public void Actualizar(DatosPlantilla datos, Guid? propietarioId, IReadOnlyList<SemanaArbol> semanas, DateTime ahora)
    {
        Nombre = datos.Nombre.Trim();
        Descripcion = string.IsNullOrWhiteSpace(datos.Descripcion) ? null : datos.Descripcion.Trim();
        Objetivo = datos.Objetivo;
        Nivel = datos.Nivel;
        PropietarioId = propietarioId;
        Global = propietarioId is null;
        ReemplazarArbol(semanas);
        FechaModificacion = ahora;
    }

    public void ReemplazarArbol(IReadOnlyList<SemanaArbol> semanas)
    {
        _semanas.Clear();
        for (var i = 0; i < semanas.Count; i++)
        {
            _semanas.Add(PlantillaSemana.Crear(Id, i + 1, semanas[i]));
        }
    }

    public IReadOnlyList<SemanaArbol> Arbol() => _semanas.OrderBy(s => s.Numero).Select(s => s.Arbol()).ToList();

    public int DiasPorSemana => _semanas.Count == 0 ? 0 : _semanas.Max(s => s.Rutinas.Count);
}

public sealed class PlantillaSemana : Entidad
{
    private readonly List<PlantillaRutina> _rutinas = [];

    private PlantillaSemana()
    {
    }

    public Guid PlantillaId { get; private set; }

    public int Numero { get; private set; }

    public IReadOnlyList<PlantillaRutina> Rutinas => _rutinas;

    internal static PlantillaSemana Crear(Guid plantillaId, int numero, SemanaArbol arbol)
    {
        var semana = new PlantillaSemana { PlantillaId = plantillaId, Numero = numero };
        for (var i = 0; i < arbol.Rutinas.Count; i++)
        {
            semana._rutinas.Add(PlantillaRutina.Crear(semana.Id, i + 1, arbol.Rutinas[i]));
        }

        return semana;
    }

    public SemanaArbol Arbol() => new(_rutinas.OrderBy(r => r.Orden).Select(r => r.Arbol()).ToList());
}

public sealed class PlantillaRutina : Entidad
{
    private readonly List<PlantillaEjercicio> _ejercicios = [];

    private PlantillaRutina()
    {
    }

    public Guid SemanaId { get; private set; }

    public string Letra { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public DayOfWeek? DiaSugerido { get; private set; }

    public int Orden { get; private set; }

    public IReadOnlyList<PlantillaEjercicio> Ejercicios => _ejercicios;

    internal static PlantillaRutina Crear(Guid semanaId, int orden, RutinaArbol arbol)
    {
        var rutina = new PlantillaRutina
        {
            SemanaId = semanaId,
            Letra = arbol.Letra.Trim().ToUpperInvariant(),
            Nombre = arbol.Nombre.Trim(),
            DiaSugerido = arbol.DiaSugerido?.ADayOfWeek(),
            Orden = orden
        };
        for (var i = 0; i < arbol.Ejercicios.Count; i++)
        {
            rutina._ejercicios.Add(PlantillaEjercicio.Crear(rutina.Id, i + 1, arbol.Ejercicios[i]));
        }

        return rutina;
    }

    public RutinaArbol Arbol() =>
        new(Id, Letra, Nombre, DiaSugerido?.ADiaSemana(), _ejercicios.OrderBy(e => e.Orden).Select(e => e.Arbol()).ToList());
}

public sealed class PlantillaEjercicio : Entidad
{
    private PlantillaEjercicio()
    {
    }

    public Guid RutinaId { get; private set; }

    public Guid EjercicioId { get; private set; }

    public int Orden { get; private set; }

    public int Series { get; private set; }

    public int? RepsMin { get; private set; }

    public int? RepsMax { get; private set; }

    public int? DuracionMin { get; private set; }

    public int? DuracionSeg { get; private set; }

    public int DescansoSeg { get; private set; }

    public string? Indicacion { get; private set; }

    internal static PlantillaEjercicio Crear(Guid rutinaId, int orden, EjercicioArbol arbol) => new()
    {
        RutinaId = rutinaId,
        EjercicioId = arbol.EjercicioId,
        Orden = orden,
        Series = arbol.Series,
        RepsMin = arbol.RepsMin,
        RepsMax = arbol.RepsMax,
        DuracionMin = arbol.DuracionMin,
        DuracionSeg = arbol.DuracionSeg,
        DescansoSeg = arbol.DescansoSeg,
        Indicacion = string.IsNullOrWhiteSpace(arbol.Indicacion) ? null : arbol.Indicacion.Trim()
    };

    public EjercicioArbol Arbol() => new(Id, EjercicioId, Series, RepsMin, RepsMax, DuracionMin, DuracionSeg, DescansoSeg, Indicacion);
}
