using Formio.Domain.Comunes;

namespace Formio.Domain.Entidades;

public sealed record DatosEjercicio(
    string Fuente,
    string IdExterno,
    string Nombre,
    string? GrupoMuscular,
    string? GrupoMuscularEs,
    string? MusculosSecundarios,
    string? Equipamiento,
    string? EquipamientoEs,
    string? Nivel,
    string? Categoria,
    string? Mecanica,
    string? Instrucciones);

public sealed class Ejercicio : Entidad
{
    private Ejercicio()
    {
    }

    public string Fuente { get; private set; } = string.Empty;

    public string IdExterno { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public string? NombreEs { get; private set; }

    public string? GrupoMuscular { get; private set; }

    public string? GrupoMuscularEs { get; private set; }

    public string? MusculosSecundarios { get; private set; }

    public string? Equipamiento { get; private set; }

    public string? EquipamientoEs { get; private set; }

    public string? Nivel { get; private set; }

    public string? Categoria { get; private set; }

    public string? Mecanica { get; private set; }

    public string? Instrucciones { get; private set; }

    public string? InstruccionesEs { get; private set; }

    public string? Imagen1Key { get; private set; }

    public string? Imagen2Key { get; private set; }

    public DateTime FechaImportacion { get; private set; }

    public static Ejercicio Crear(DatosEjercicio datos, DateTime ahora)
    {
        var ejercicio = new Ejercicio { Fuente = datos.Fuente, IdExterno = datos.IdExterno };
        ejercicio.Actualizar(datos, ahora);
        return ejercicio;
    }

    public void Actualizar(DatosEjercicio datos, DateTime ahora)
    {
        Nombre = datos.Nombre;
        GrupoMuscular = datos.GrupoMuscular;
        GrupoMuscularEs = datos.GrupoMuscularEs;
        MusculosSecundarios = datos.MusculosSecundarios;
        Equipamiento = datos.Equipamiento;
        EquipamientoEs = datos.EquipamientoEs;
        Nivel = datos.Nivel;
        Categoria = datos.Categoria;
        Mecanica = datos.Mecanica;
        if (!string.Equals(Instrucciones, datos.Instrucciones, StringComparison.Ordinal))
        {
            Instrucciones = datos.Instrucciones;
            InstruccionesEs = null;
        }

        FechaImportacion = ahora;
    }

    public void Traducir(string? nombreEs, string? instruccionesEs)
    {
        if (!string.IsNullOrWhiteSpace(nombreEs))
        {
            NombreEs = nombreEs.Trim();
        }

        if (!string.IsNullOrWhiteSpace(instruccionesEs))
        {
            InstruccionesEs = instruccionesEs.Trim();
        }
    }

    public void AsignarImagenes(string? imagen1Key, string? imagen2Key)
    {
        Imagen1Key = imagen1Key ?? Imagen1Key;
        Imagen2Key = imagen2Key ?? Imagen2Key;
    }

    public string? ImagenKey(int indice) => indice switch
    {
        0 => Imagen1Key,
        1 => Imagen2Key,
        _ => null
    };
}
