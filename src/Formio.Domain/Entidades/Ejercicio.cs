using Formio.Domain.Comunes;
using Formio.Domain.Enums;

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

/// <summary>Datos de un ejercicio cargado a mano (global o propio) o de la corrección de uno del catálogo, en español.</summary>
public sealed record DatosEjercicioManual(
    string Nombre,
    string? GrupoMuscular,
    IReadOnlyList<string> MusculosSecundarios,
    string? Equipamiento,
    string? Instrucciones);

public sealed class Ejercicio : Entidad
{
    public const string FuenteFormio = "formio";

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

    public OrigenEjercicio Origen { get; private set; } = OrigenEjercicio.Catalogo;

    /// <summary>Admin (global) o profe (propio) que lo cargó. Null en los del catálogo.</summary>
    public Guid? CreadoPorId { get; private set; }

    public DateTime? FechaModificacion { get; private set; }

    /// <summary>El admin corrigió los textos en español de uno del catálogo: la importación ya no los pisa.</summary>
    public bool Corregido { get; private set; }

    public static Ejercicio Crear(DatosEjercicio datos, DateTime ahora)
    {
        var ejercicio = new Ejercicio { Fuente = datos.Fuente, IdExterno = datos.IdExterno };
        ejercicio.Actualizar(datos, ahora);
        return ejercicio;
    }

    /// <summary>Ejercicio global (del admin) o propio (de un profe), con los textos en español.</summary>
    public static Ejercicio CrearManual(OrigenEjercicio origen, Guid creadoPorId, DatosEjercicioManual datos, DateTime ahora)
    {
        if (origen == OrigenEjercicio.Catalogo)
        {
            throw new ArgumentException("Un ejercicio del catálogo solo se importa.", nameof(origen));
        }

        var ejercicio = new Ejercicio { Origen = origen, CreadoPorId = creadoPorId, Fuente = FuenteFormio, FechaImportacion = ahora };
        ejercicio.IdExterno = ejercicio.Id.ToString("N");
        ejercicio.EditarManual(datos, ahora);
        return ejercicio;
    }

    public void EditarManual(DatosEjercicioManual datos, DateTime ahora)
    {
        if (Origen == OrigenEjercicio.Catalogo)
        {
            throw new InvalidOperationException("Los del catálogo se corrigen con Corregir.");
        }

        Nombre = datos.Nombre.Trim();
        NombreEs = Nombre;
        GrupoMuscular = Limpiar(datos.GrupoMuscular);
        GrupoMuscularEs = GrupoMuscular;
        MusculosSecundarios = UnirMusculos(datos.MusculosSecundarios);
        Equipamiento = Limpiar(datos.Equipamiento);
        EquipamientoEs = Equipamiento;
        Instrucciones = Limpiar(datos.Instrucciones);
        InstruccionesEs = Instrucciones;
        FechaModificacion = ahora;
    }

    /// <summary>Corrección del admin de los textos en español de uno del catálogo (los datos de origen no cambian).</summary>
    public void Corregir(DatosEjercicioManual datos, DateTime ahora)
    {
        if (Origen != OrigenEjercicio.Catalogo)
        {
            EditarManual(datos, ahora);
            return;
        }

        NombreEs = datos.Nombre.Trim();
        GrupoMuscularEs = Limpiar(datos.GrupoMuscular);
        EquipamientoEs = Limpiar(datos.Equipamiento);
        InstruccionesEs = Limpiar(datos.Instrucciones);
        Corregido = true;
        FechaModificacion = ahora;
    }

    public void Actualizar(DatosEjercicio datos, DateTime ahora)
    {
        Nombre = datos.Nombre;
        GrupoMuscular = datos.GrupoMuscular;
        MusculosSecundarios = datos.MusculosSecundarios;
        Equipamiento = datos.Equipamiento;
        Nivel = datos.Nivel;
        Categoria = datos.Categoria;
        Mecanica = datos.Mecanica;
        if (!Corregido)
        {
            GrupoMuscularEs = datos.GrupoMuscularEs;
            EquipamientoEs = datos.EquipamientoEs;
        }

        if (!string.Equals(Instrucciones, datos.Instrucciones, StringComparison.Ordinal))
        {
            Instrucciones = datos.Instrucciones;
            if (!Corregido)
            {
                InstruccionesEs = null;
            }
        }

        FechaImportacion = ahora;
    }

    /// <summary>Traducción automática (importación o IA): no pisa lo que corrigió el admin.</summary>
    public void Traducir(string? nombreEs, string? instruccionesEs)
    {
        if (Corregido)
        {
            return;
        }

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

    /// <summary>Reemplaza (o quita, con null) la imagen 1 o 2 de un ejercicio cargado o corregido a mano.</summary>
    public void CambiarImagen(int numero, string? clave, DateTime ahora)
    {
        switch (numero)
        {
            case 1:
                Imagen1Key = clave;
                break;
            case 2:
                Imagen2Key = clave;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(numero), "La imagen es la 1 o la 2.");
        }

        FechaModificacion = ahora;
    }

    public static string? UnirMusculos(IReadOnlyList<string> musculos)
    {
        var limpios = musculos.Select(m => m.Trim()).Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return limpios.Count == 0 ? null : string.Join(",", limpios);
    }

    private static string? Limpiar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public string? ImagenKey(int indice) => indice switch
    {
        0 => Imagen1Key,
        1 => Imagen2Key,
        _ => null
    };
}
