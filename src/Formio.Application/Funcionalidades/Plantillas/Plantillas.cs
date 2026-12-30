using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Plantillas;

public sealed record PlantillaDto(
    Guid Id,
    string Nombre,
    string? Descripcion,
    ObjetivoPlantilla Objetivo,
    NivelPlantilla Nivel,
    bool Global,
    PersonaRefDto? Propietario,
    bool Editable,
    int AsignacionesActivas,
    DateTime FechaModificacion,
    IReadOnlyList<SemanaArbolDto> Semanas);

public sealed record PlantillaResumenDto(
    Guid Id,
    string Nombre,
    string? Descripcion,
    ObjetivoPlantilla Objetivo,
    NivelPlantilla Nivel,
    bool Global,
    PersonaRefDto? Propietario,
    int Semanas,
    int DiasPorSemana,
    int AsignacionesActivas,
    bool Editable,
    DateTime FechaModificacion);

/// <summary>Datos y árbol completo de una plantilla (<c>PlantillaInput</c>).</summary>
public interface IPlantillaInput
{
    string Nombre { get; }
    string? Descripcion { get; }
    ObjetivoPlantilla Objetivo { get; }
    NivelPlantilla Nivel { get; }
    bool? Global { get; }
    Guid? PropietarioId { get; }
    IReadOnlyList<SemanaArbol> Semanas { get; }
}

public abstract class ReglasPlantilla<T> : AbstractValidator<T> where T : IPlantillaInput
{
    protected ReglasPlantilla()
    {
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("Completá el nombre.")
            .Length(2, 100).WithMessage("El nombre tiene que tener entre 2 y 100 caracteres.");
        RuleFor(x => x.Descripcion).MaximumLength(1000);
        RuleFor(x => x.Objetivo).IsInEnum();
        RuleFor(x => x.Nivel).IsInEnum();
    }
}

internal static class DuenioPlantilla
{
    /// <summary>
    /// Dueño de una plantilla según quién guarda: el profe, siempre él; el admin, un profe activo si manda
    /// <c>propietarioId</c> (con <c>global</c> en false o sin mandar) o global.
    /// </summary>
    public static async Task<Result<Guid?>> ResolverAsync(IFormioDbContext db, IUsuarioActual actual, IPlantillaInput input, CancellationToken ct)
    {
        if (!actual.EsAdmin)
        {
            return actual.EsProfe
                ? (Guid?)actual.Id
                : Error.Prohibido(CodigosError.SinPermiso, "Solo profes y admins arman plantillas.");
        }

        if (input.PropietarioId is not { } propietario || input.Global == true)
        {
            return (Guid?)null;
        }

        var esProfe = await db.Usuarios.AnyAsync(u => u.Id == propietario && u.Activo && u.Roles.Any(r => r.Rol == RolUsuario.Profe), ct);
        return esProfe
            ? (Guid?)propietario
            : Error.Validacion(CodigosError.ProfeInvalido, "Elegí un profe activo como dueño.", [new DetalleError("propietarioId", "Elegí un profe activo.")]);
    }
}

// ---------- Consultas ----------

public sealed record ListarPlantillasConsulta(
    string? Buscar = null,
    ObjetivoPlantilla? Objetivo = null,
    NivelPlantilla? Nivel = null,
    string? Alcance = null,
    int Pagina = 1,
    int Tamanio = 50) : IRequest<Result<Paginado<PlantillaResumenDto>>>;

public sealed class ListarPlantillasValidador : AbstractValidator<ListarPlantillasConsulta>
{
    public ListarPlantillasValidador()
    {
        RuleFor(x => x.Buscar).MaximumLength(100);
        RuleFor(x => x.Alcance).Must(a => a is null or "propias" or "globales").WithMessage("El alcance es propias o globales.");
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Tamanio).InclusiveBetween(1, 100);
    }
}

public sealed class ListarPlantillasHandler(ServicioPlantillas plantillas, IUsuarioActual actual)
    : IRequestHandler<ListarPlantillasConsulta, Result<Paginado<PlantillaResumenDto>>>
{
    public async Task<Result<Paginado<PlantillaResumenDto>>> Handle(ListarPlantillasConsulta request, CancellationToken cancellationToken)
    {
        var consulta = plantillas.Visibles().AsNoTracking();
        if (request.Alcance == "globales")
        {
            consulta = consulta.Where(p => p.Global);
        }
        else if (request.Alcance == "propias")
        {
            var id = actual.Id;
            consulta = actual.EsAdmin ? consulta.Where(p => !p.Global) : consulta.Where(p => p.PropietarioId == id);
        }

        if (request.Objetivo is { } objetivo)
        {
            consulta = consulta.Where(p => p.Objetivo == objetivo);
        }

        if (request.Nivel is { } nivel)
        {
            consulta = consulta.Where(p => p.Nivel == nivel);
        }

        if (!string.IsNullOrWhiteSpace(request.Buscar))
        {
            var texto = request.Buscar.Trim().ToLower();
            consulta = consulta.Where(p => p.Nombre.ToLower().Contains(texto));
        }

        var total = await consulta.CountAsync(cancellationToken);
        var pagina = await consulta
            .OrderByDescending(p => p.FechaModificacion).ThenBy(p => p.Id)
            .Skip((request.Pagina - 1) * request.Tamanio).Take(request.Tamanio)
            .Include(p => p.Semanas).ThenInclude(s => s.Rutinas)
            .ToListAsync(cancellationToken);

        var ids = pagina.Select(p => p.Id).ToList();
        var asignaciones = await plantillas.AsignacionesActivasAsync(ids, cancellationToken);
        var propietarios = await plantillas.PropietariosAsync(pagina.Select(p => p.PropietarioId), cancellationToken);
        var items = pagina.Select(p => new PlantillaResumenDto(
            p.Id, p.Nombre, p.Descripcion, p.Objetivo, p.Nivel, p.Global,
            p.PropietarioId is { } duenio ? propietarios.GetValueOrDefault(duenio) : null,
            p.Semanas.Count, p.DiasPorSemana, asignaciones.GetValueOrDefault(p.Id), plantillas.PuedeEditar(p), p.FechaModificacion)).ToList();
        return new Paginado<PlantillaResumenDto>(items, total, request.Pagina, request.Tamanio);
    }
}

public sealed record ObtenerPlantillaConsulta(Guid Id) : IRequest<Result<PlantillaDto>>;

public sealed class ObtenerPlantillaHandler(ServicioPlantillas plantillas) : IRequestHandler<ObtenerPlantillaConsulta, Result<PlantillaDto>>
{
    public async Task<Result<PlantillaDto>> Handle(ObtenerPlantillaConsulta request, CancellationToken cancellationToken)
    {
        var plantilla = await plantillas.CargarAsync(request.Id, cancellationToken, seguimiento: false);
        return plantilla is null ? ErroresPlantillas.NoEncontrada : await plantillas.MapearAsync(plantilla, cancellationToken);
    }
}

// ---------- Alta, edición y baja ----------

public sealed record CrearPlantillaComando(
    string Nombre,
    string? Descripcion,
    ObjetivoPlantilla Objetivo,
    NivelPlantilla Nivel,
    bool? Global,
    Guid? PropietarioId,
    IReadOnlyList<SemanaArbol> Semanas) : IRequest<Result<PlantillaDto>>, IPlantillaInput;

public sealed class CrearPlantillaValidador : ReglasPlantilla<CrearPlantillaComando>;

public sealed class CrearPlantillaHandler(IFormioDbContext db, IUsuarioActual actual, IReloj reloj, ServicioPlantillas plantillas)
    : IRequestHandler<CrearPlantillaComando, Result<PlantillaDto>>
{
    public async Task<Result<PlantillaDto>> Handle(CrearPlantillaComando request, CancellationToken cancellationToken)
    {
        var duenio = await DuenioPlantilla.ResolverAsync(db, actual, request, cancellationToken);
        if (duenio.EsFallido)
        {
            return duenio.Error;
        }

        var errores = await plantillas.ValidarAsync(request.Semanas, duenio.Value, cancellationToken);
        if (errores.Count > 0)
        {
            return ServicioPlantillas.ErrorValidacion(errores);
        }

        var plantilla = Plantilla.Crear(new DatosPlantilla(request.Nombre, request.Descripcion, request.Objetivo, request.Nivel),
            duenio.Value, actual.Id, request.Semanas, reloj.UtcAhora);
        db.Plantillas.Add(plantilla);
        await db.SaveChangesAsync(cancellationToken);
        return await plantillas.MapearAsync(plantilla, cancellationToken);
    }
}

public sealed record ActualizarPlantillaComando(
    Guid Id,
    string Nombre,
    string? Descripcion,
    ObjetivoPlantilla Objetivo,
    NivelPlantilla Nivel,
    bool? Global,
    Guid? PropietarioId,
    IReadOnlyList<SemanaArbol> Semanas) : IRequest<Result<PlantillaDto>>, IPlantillaInput;

public sealed class ActualizarPlantillaValidador : ReglasPlantilla<ActualizarPlantillaComando>;

/// <summary>Guardado atómico: datos y árbol completo en un solo SaveChanges (una transacción).</summary>
public sealed class ActualizarPlantillaHandler(IFormioDbContext db, IUsuarioActual actual, IReloj reloj, ServicioPlantillas plantillas)
    : IRequestHandler<ActualizarPlantillaComando, Result<PlantillaDto>>
{
    public async Task<Result<PlantillaDto>> Handle(ActualizarPlantillaComando request, CancellationToken cancellationToken)
    {
        var editable = await plantillas.EditableAsync(request.Id, cancellationToken);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        var plantilla = editable.Value;
        Guid? duenio = plantilla.PropietarioId;
        if (actual.EsAdmin)
        {
            var resuelto = await DuenioPlantilla.ResolverAsync(db, actual, request, cancellationToken);
            if (resuelto.EsFallido)
            {
                return resuelto.Error;
            }

            duenio = resuelto.Value;
        }

        var errores = await plantillas.ValidarAsync(request.Semanas, duenio, cancellationToken);
        if (errores.Count > 0)
        {
            return ServicioPlantillas.ErrorValidacion(errores);
        }

        plantilla.Actualizar(new DatosPlantilla(request.Nombre, request.Descripcion, request.Objetivo, request.Nivel), duenio,
            request.Semanas, reloj.UtcAhora);
        await db.SaveChangesAsync(cancellationToken);
        return await plantillas.MapearAsync(plantilla, cancellationToken);
    }
}

public sealed record EliminarPlantillaComando(Guid Id) : IRequest<Result>;

/// <summary>Solo sin planes activos asignados desde ella; los planes cerrados conservan su copia.</summary>
public sealed class EliminarPlantillaHandler(IFormioDbContext db, ServicioPlantillas plantillas) : IRequestHandler<EliminarPlantillaComando, Result>
{
    public async Task<Result> Handle(EliminarPlantillaComando request, CancellationToken cancellationToken)
    {
        var editable = await plantillas.EditableAsync(request.Id, cancellationToken);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        var activas = await plantillas.AsignacionesActivasAsync([request.Id], cancellationToken);
        if (activas.GetValueOrDefault(request.Id) > 0)
        {
            return Error.Conflicto(CodigosError.PlantillaConAsignaciones,
                "La plantilla tiene alumnos con el plan activo. Asignales otro plan antes de eliminarla.");
        }

        var cerrados = await db.PlanesEntrenamiento.Where(p => p.PlantillaId == request.Id).ToListAsync(cancellationToken);
        cerrados.ForEach(p => p.DesvincularPlantilla());
        db.Plantillas.Remove(editable.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Exito();
    }
}

// ---------- Duplicados ----------

public sealed record DuplicarPlantillaComando(Guid Id, string? Nombre) : IRequest<Result<PlantillaDto>>;

public sealed class DuplicarPlantillaValidador : AbstractValidator<DuplicarPlantillaComando>
{
    public DuplicarPlantillaValidador() => RuleFor(x => x.Nombre).Length(2, 100).When(x => !string.IsNullOrWhiteSpace(x.Nombre));
}

/// <summary>
/// Copia completa: queda del profe que duplica (propia) o, si duplica el admin, global. Una plantilla de otro profe con
/// ejercicios propios de ese profe no se puede copiar como global (los ejercicios no serían visibles para los demás).
/// </summary>
public sealed class DuplicarPlantillaHandler(IFormioDbContext db, IUsuarioActual actual, IReloj reloj, ServicioPlantillas plantillas)
    : IRequestHandler<DuplicarPlantillaComando, Result<PlantillaDto>>
{
    public async Task<Result<PlantillaDto>> Handle(DuplicarPlantillaComando request, CancellationToken cancellationToken)
    {
        if (!actual.EsAdmin && !actual.EsProfe)
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Solo profes y admins duplican plantillas.");
        }

        var original = await plantillas.CargarAsync(request.Id, cancellationToken, seguimiento: false);
        if (original is null)
        {
            return ErroresPlantillas.NoEncontrada;
        }

        Guid? duenio = actual.EsAdmin ? null : actual.Id;
        var semanas = original.Arbol().Select(ArbolPlan.SinIds).ToList();
        var errores = await plantillas.ValidarAsync(semanas, duenio, cancellationToken);
        if (errores.Count > 0)
        {
            return ServicioPlantillas.ErrorValidacion(errores);
        }

        var nombre = string.IsNullOrWhiteSpace(request.Nombre) ? Recortar($"Copia de {original.Nombre}") : request.Nombre.Trim();
        var copia = Plantilla.Crear(new DatosPlantilla(nombre, original.Descripcion, original.Objetivo, original.Nivel), duenio, actual.Id,
            semanas, reloj.UtcAhora);
        db.Plantillas.Add(copia);
        await db.SaveChangesAsync(cancellationToken);
        return await plantillas.MapearAsync(copia, cancellationToken);
    }

    private static string Recortar(string nombre) => nombre.Length <= 100 ? nombre : nombre[..100];
}

public sealed record DuplicarSemanaComando(Guid Id, int Numero, int? DespuesDe) : IRequest<Result<PlantillaDto>>;

public sealed class DuplicarSemanaHandler(IFormioDbContext db, IReloj reloj, ServicioPlantillas plantillas)
    : IRequestHandler<DuplicarSemanaComando, Result<PlantillaDto>>
{
    public async Task<Result<PlantillaDto>> Handle(DuplicarSemanaComando request, CancellationToken cancellationToken)
    {
        var editable = await plantillas.EditableAsync(request.Id, cancellationToken);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        var plantilla = editable.Value;
        var arbol = plantilla.Arbol();
        if (request.Numero < 1 || request.Numero > arbol.Count)
        {
            return Error.NoEncontrado(CodigosError.SemanaNoEncontrada, "No existe esa semana.");
        }

        if (arbol.Count >= ArbolPlan.MaxSemanas)
        {
            return Error.Validacion(CodigosError.Validacion, $"Hasta {ArbolPlan.MaxSemanas} semanas.");
        }

        var nuevo = ArbolPlan.DuplicarSemana(arbol, request.Numero, request.DespuesDe);
        plantilla.Actualizar(new DatosPlantilla(plantilla.Nombre, plantilla.Descripcion, plantilla.Objetivo, plantilla.Nivel),
            plantilla.PropietarioId, nuevo, reloj.UtcAhora);
        await db.SaveChangesAsync(cancellationToken);
        return await plantillas.MapearAsync(plantilla, cancellationToken);
    }
}

public sealed record DuplicarRutinaComando(Guid Id, Guid RutinaId) : IRequest<Result<PlantillaDto>>;

public sealed class DuplicarRutinaHandler(IFormioDbContext db, IReloj reloj, ServicioPlantillas plantillas)
    : IRequestHandler<DuplicarRutinaComando, Result<PlantillaDto>>
{
    public async Task<Result<PlantillaDto>> Handle(DuplicarRutinaComando request, CancellationToken cancellationToken)
    {
        var editable = await plantillas.EditableAsync(request.Id, cancellationToken);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        var plantilla = editable.Value;
        var arbol = plantilla.Arbol();
        for (var s = 0; s < arbol.Count; s++)
        {
            var indice = arbol[s].Rutinas.ToList().FindIndex(r => r.Id == request.RutinaId);
            if (indice < 0)
            {
                continue;
            }

            if (arbol[s].Rutinas.Count >= ArbolPlan.MaxRutinasPorSemana)
            {
                return Error.Validacion(CodigosError.Validacion, $"Hasta {ArbolPlan.MaxRutinasPorSemana} rutinas por semana.");
            }

            var nuevo = ArbolPlan.DuplicarRutina(arbol, s + 1, indice);
            plantilla.Actualizar(new DatosPlantilla(plantilla.Nombre, plantilla.Descripcion, plantilla.Objetivo, plantilla.Nivel),
                plantilla.PropietarioId, nuevo, reloj.UtcAhora);
            await db.SaveChangesAsync(cancellationToken);
            return await plantillas.MapearAsync(plantilla, cancellationToken);
        }

        return Error.NoEncontrado(CodigosError.RutinaNoEncontrada, "No existe esa rutina en la plantilla.");
    }
}

// ---------- Seed ----------

public sealed record SembrarPlantillaInicialComando : IRequest<Result<bool>>;

/// <summary>
/// Crea la plantilla global "Inicial bajo impacto" si no existe y están importados todos los ejercicios de la tabla de
/// equivalencias. Idempotente: corre al arrancar y al terminar cada importación del catálogo.
/// </summary>
public sealed class SembrarPlantillaInicialHandler(IFormioDbContext db, IReloj reloj) : IRequestHandler<SembrarPlantillaInicialComando, Result<bool>>
{
    public async Task<Result<bool>> Handle(SembrarPlantillaInicialComando request, CancellationToken cancellationToken)
    {
        if (await db.Plantillas.AnyAsync(p => p.Global && p.Nombre == PlantillaInicialBajoImpacto.Nombre, cancellationToken))
        {
            return false;
        }

        var propietario = await db.PropietarioIdAsync(cancellationToken);
        if (propietario is null)
        {
            return false;
        }

        var ids = EquivalenciasCatalogoPlan.IdsExternos;
        var catalogo = await db.Ejercicios.AsNoTracking()
            .Where(e => e.Fuente == EquivalenciasCatalogoPlan.Fuente && ids.Contains(e.IdExterno))
            .Select(e => new { e.Id, e.IdExterno })
            .ToDictionaryAsync(e => e.IdExterno, e => e.Id, StringComparer.Ordinal, cancellationToken);

        var semanas = PlantillaInicialBajoImpacto.Construir(clave =>
            EquivalenciasCatalogoPlan.De(clave)?.IdExterno is { } externo && catalogo.TryGetValue(externo, out var id) ? id : null);
        if (semanas is null)
        {
            return false;
        }

        db.Plantillas.Add(Plantilla.Crear(PlantillaInicialBajoImpacto.Datos, null, propietario.Value, semanas, reloj.UtcAhora));
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
