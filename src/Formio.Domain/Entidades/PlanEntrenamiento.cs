using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;

namespace Formio.Domain.Entidades;

public sealed class PlanEntrenamiento : Entidad
{
    private readonly List<RutinaPlan> _rutinas = [];

    private PlanEntrenamiento()
    {
    }

    public DateOnly FechaInicio { get; private set; }

    public bool Activo { get; private set; }

    public string Descripcion { get; private set; } = string.Empty;

    public DateTime FechaCreacion { get; private set; }

    public IReadOnlyList<RutinaPlan> Rutinas => _rutinas;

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

    public void Desactivar() => Activo = false;

    public RutinaPlan? Rutina(string codigo) =>
        _rutinas.FirstOrDefault(r => string.Equals(r.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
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

    public IReadOnlyList<RutinaEjercicio> Ejercicios => _ejercicios;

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

    public Prescripcion Prescribir(int semana) => ProgresionPlan.Prescribir(Tipo, semana, DuracionMinBase, EsCalentamiento);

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
}
