using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Comunes;

/// <summary>
/// Qué ejercicios propios ve el usuario: todos (admin) o los de un profe (el profe, los suyos; el alumno, los de su
/// profe). Los del catálogo y los globales los ve cualquiera.
/// </summary>
public sealed record AlcanceEjercicios(bool Todos, Guid? Profe)
{
    /// <summary>Filtro SQL sobre la tabla <c>Ejercicios</c> con alias <c>e</c> (parámetros <c>@Todos</c> y <c>@ProfeVisible</c>).</summary>
    public const string Sql = "(e.`Origen` <> 3 OR @Todos = 1 OR e.`CreadoPorId` = @ProfeVisible)";

    public bool Ve(Ejercicio ejercicio) =>
        ejercicio.Origen != OrigenEjercicio.Propio || Todos || (Profe is not null && ejercicio.CreadoPorId == Profe);
}

/// <summary>
/// Quién ve a quién: el admin ve a todos; el profe, a sus alumnos (<c>ProfeId</c>); el alumno, solo a sí mismo.
/// Un alumno que no es visible se responde como inexistente (404).
/// </summary>
public sealed class ServicioVisibilidad(IFormioDbContext db, IUsuarioActual actual)
{
    /// <summary>Alumnos que el usuario actual puede ver (vacío si no es admin ni profe).</summary>
    public IQueryable<Usuario> Alumnos()
    {
        var alumnos = db.Usuarios.Where(u => u.Roles.Any(r => r.Rol == RolUsuario.Alumno));
        if (actual.EsAdmin)
        {
            return alumnos;
        }

        var id = actual.Id;
        return actual.EsProfe ? alumnos.Where(u => u.ProfeId == id) : alumnos.Where(_ => false);
    }

    public Task<Usuario?> AlumnoAsync(Guid alumnoId, CancellationToken ct) =>
        Alumnos().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == alumnoId, ct);

    public Task<bool> PuedeVerAlumnoAsync(Guid alumnoId, CancellationToken ct) =>
        Alumnos().AnyAsync(u => u.Id == alumnoId, ct);

    /// <summary>Usuario que el actual puede gestionar: el admin, a cualquiera; el profe, a sus alumnos.</summary>
    public Task<Usuario?> GestionableAsync(Guid usuarioId, CancellationToken ct) =>
        actual.EsAdmin
            ? db.Usuarios.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == usuarioId, ct)
            : AlumnoAsync(usuarioId, ct);

    public async Task<AlcanceEjercicios> AlcanceEjerciciosAsync(CancellationToken ct)
    {
        if (actual.EsAdmin)
        {
            return new AlcanceEjercicios(true, null);
        }

        if (actual.EsProfe)
        {
            return new AlcanceEjercicios(false, actual.Id);
        }

        var profe = await db.Usuarios.AsNoTracking().Where(u => u.Id == actual.Id).Select(u => u.ProfeId).FirstOrDefaultAsync(ct);
        return new AlcanceEjercicios(false, profe);
    }

    public async Task<IQueryable<Ejercicio>> EjerciciosVisiblesAsync(CancellationToken ct)
    {
        var alcance = await AlcanceEjerciciosAsync(ct);
        if (alcance.Todos)
        {
            return db.Ejercicios;
        }

        var profe = alcance.Profe;
        return db.Ejercicios.Where(e => e.Origen != OrigenEjercicio.Propio || (profe != null && e.CreadoPorId == profe));
    }

    /// <summary>El dueño es el usuario más antiguo: no se desactiva, no se le resetea la contraseña ni pierde el admin.</summary>
    public async Task<bool> EsPropietarioAsync(Guid usuarioId, CancellationToken ct) =>
        await db.PropietarioIdAsync(ct) == usuarioId;
}
