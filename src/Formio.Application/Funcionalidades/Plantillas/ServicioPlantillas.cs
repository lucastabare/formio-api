using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Plantillas;

/// <summary>
/// Visibilidad y permisos de plantillas: el profe ve las suyas y las globales y edita solo las suyas; el admin ve y edita
/// todas. También valida los ejercicios del árbol y arma los DTO.
/// </summary>
public sealed class ServicioPlantillas(IFormioDbContext db, IUsuarioActual actual, MapeadorArbol mapeador)
{
    public IQueryable<Plantilla> Visibles()
    {
        if (actual.EsAdmin)
        {
            return db.Plantillas;
        }

        var id = actual.Id;
        return actual.EsProfe ? db.Plantillas.Where(p => p.Global || p.PropietarioId == id) : db.Plantillas.Where(_ => false);
    }

    public Task<Plantilla?> CargarAsync(Guid id, CancellationToken ct, bool seguimiento = true)
    {
        var consulta = Visibles().Include(p => p.Semanas).ThenInclude(s => s.Rutinas).ThenInclude(r => r.Ejercicios).AsQueryable();
        if (!seguimiento)
        {
            consulta = consulta.AsNoTracking();
        }

        return consulta.FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public bool PuedeEditar(Plantilla plantilla) => actual.EsAdmin || (plantilla.PropietarioId is { } duenio && duenio == actual.Id);

    /// <summary>La plantilla editable o 404 (no la ve) / 403 (la ve pero es de otro o global).</summary>
    public async Task<Result<Plantilla>> EditableAsync(Guid id, CancellationToken ct)
    {
        var plantilla = await CargarAsync(id, ct);
        if (plantilla is null)
        {
            return ErroresPlantillas.NoEncontrada;
        }

        return PuedeEditar(plantilla)
            ? plantilla
            : Error.Prohibido(CodigosError.SinPermiso, "Solo podés editar tus plantillas. Duplicala para tener una copia propia.");
    }

    /// <summary>
    /// Reglas del árbol y ejercicios visibles para el dueño: en una global solo del catálogo o globales; en una de un
    /// profe, además los propios de ese profe.
    /// </summary>
    public async Task<IReadOnlyList<ErrorArbol>> ValidarAsync(IReadOnlyList<SemanaArbol> semanas, Guid? propietarioId, CancellationToken ct)
    {
        var errores = ArbolPlan.Validar(semanas).ToList();
        if (errores.Count > 0)
        {
            return errores;
        }

        var ids = semanas.SelectMany(s => s.Rutinas).SelectMany(r => r.Ejercicios).Select(e => e.EjercicioId).Distinct().ToList();
        var validos = await db.Ejercicios.AsNoTracking()
            .Where(e => ids.Contains(e.Id) && (e.Origen != OrigenEjercicio.Propio || (propietarioId != null && e.CreadoPorId == propietarioId)))
            .Select(e => e.Id)
            .ToListAsync(ct);
        var conjunto = validos.ToHashSet();
        for (var s = 0; s < semanas.Count; s++)
        {
            for (var r = 0; r < semanas[s].Rutinas.Count; r++)
            {
                var ejercicios = semanas[s].Rutinas[r].Ejercicios;
                for (var e = 0; e < ejercicios.Count; e++)
                {
                    if (!conjunto.Contains(ejercicios[e].EjercicioId))
                    {
                        errores.Add(new($"semanas[{s}].rutinas[{r}].ejercicios[{e}].ejercicioId",
                            propietarioId is null
                                ? "Ese ejercicio no existe o es propio de un profe (una plantilla global usa solo del catálogo o globales)."
                                : "Ese ejercicio no existe o no está disponible para el dueño de la plantilla."));
                    }
                }
            }
        }

        return errores;
    }

    public static Error ErrorValidacion(IReadOnlyList<ErrorArbol> errores) =>
        Error.Validacion(CodigosError.Validacion, "La plantilla tiene errores.", errores.Select(e => new DetalleError(e.Campo, e.Mensaje)).ToList());

    /// <summary>Cantidad de planes activos de alumnos que salieron de cada plantilla.</summary>
    public async Task<Dictionary<Guid, int>> AsignacionesActivasAsync(IReadOnlyCollection<Guid> plantillas, CancellationToken ct) =>
        await db.PlanesEntrenamiento.AsNoTracking()
            .Where(p => p.Activo && p.PlantillaId != null && plantillas.Contains(p.PlantillaId.Value))
            .GroupBy(p => p.PlantillaId!.Value)
            .Select(g => new { Id = g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Cantidad, ct);

    public async Task<Dictionary<Guid, PersonaRefDto>> PropietariosAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var lista = ids.OfType<Guid>().Distinct().ToList();
        return await db.Usuarios.AsNoTracking()
            .Where(u => lista.Contains(u.Id))
            .Select(u => new { u.Id, u.Nombre, u.Apellido })
            .ToDictionaryAsync(u => u.Id, u => new PersonaRefDto(u.Id, u.Nombre, u.Apellido), ct);
    }

    public async Task<PlantillaDto> MapearAsync(Plantilla plantilla, CancellationToken ct)
    {
        var asignaciones = await AsignacionesActivasAsync([plantilla.Id], ct);
        var propietarios = await PropietariosAsync([plantilla.PropietarioId], ct);
        return new PlantillaDto(
            plantilla.Id,
            plantilla.Nombre,
            plantilla.Descripcion,
            plantilla.Objetivo,
            plantilla.Nivel,
            plantilla.Global,
            plantilla.PropietarioId is { } p ? propietarios.GetValueOrDefault(p) : null,
            PuedeEditar(plantilla),
            asignaciones.GetValueOrDefault(plantilla.Id),
            plantilla.FechaModificacion,
            await mapeador.MapearAsync(plantilla.Arbol(), ct));
    }
}

internal static class ErroresPlantillas
{
    public static Error NoEncontrada => Error.NoEncontrado(CodigosError.PlantillaNoEncontrada, "No existe esa plantilla.");
}
