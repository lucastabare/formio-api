using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Asignacion;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Usuarios;

// ---------- Listado ----------

public sealed record ListarUsuariosConsulta(
    RolUsuario? Rol = null,
    string? Estado = null,
    Guid? ProfeId = null,
    bool? ConPlan = null,
    string? Buscar = null,
    int Pagina = 1,
    int Tamanio = 25,
    string? Orden = null,
    string? Direccion = null) : IRequest<Result<Paginado<UsuarioDto>>>;

public sealed class ListarUsuariosValidador : AbstractValidator<ListarUsuariosConsulta>
{
    public static readonly string[] Ordenes = ["nombre", "email", "alta", "ultimoPesaje", "adherencia"];

    public ListarUsuariosValidador()
    {
        RuleFor(x => x.Rol).Must(r => r is null or RolUsuario.Alumno or RolUsuario.Profe)
            .WithMessage("El rol tiene que ser profe o alumno.");
        RuleFor(x => x.Estado).Must(e => e is null or "activo" or "inactivo").WithMessage("El estado tiene que ser activo o inactivo.");
        RuleFor(x => x.Buscar).MaximumLength(100);
        RuleFor(x => x.Pagina).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Tamanio).InclusiveBetween(1, 100);
        RuleFor(x => x.Orden).Must(o => o is null || Ordenes.Contains(o, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Orden inválido.");
        RuleFor(x => x.Direccion).Must(d => d is null or "asc" or "desc").WithMessage("La dirección tiene que ser asc o desc.");
    }
}

/// <summary>
/// Alumnos visibles (o profes, solo admin). Los filtros de texto y estado van en la base; el orden por último pesaje o
/// adherencia y el filtro por plan se resuelven sobre el resultado enriquecido (la cantidad de alumnos de un profe es chica).
/// </summary>
public sealed class ListarUsuariosHandler(IFormioDbContext db, IUsuarioActual actual, ServicioVisibilidad visibilidad, ServicioUsuarios usuarios)
    : IRequestHandler<ListarUsuariosConsulta, Result<Paginado<UsuarioDto>>>
{
    public async Task<Result<Paginado<UsuarioDto>>> Handle(ListarUsuariosConsulta request, CancellationToken cancellationToken)
    {
        var rol = request.Rol ?? RolUsuario.Alumno;
        if (rol == RolUsuario.Profe && !actual.EsAdmin)
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Solo el admin ve la lista de profes.");
        }

        var consulta = rol == RolUsuario.Profe
            ? db.Usuarios.Where(u => u.Roles.Any(r => r.Rol == RolUsuario.Profe))
            : visibilidad.Alumnos();

        if (request.Estado is { } estado)
        {
            var activo = estado == "activo";
            consulta = consulta.Where(u => u.Activo == activo);
        }

        if (request.ProfeId is { } profeId && rol == RolUsuario.Alumno)
        {
            consulta = consulta.Where(u => u.ProfeId == profeId);
        }

        if (!string.IsNullOrWhiteSpace(request.Buscar))
        {
            var texto = request.Buscar.Trim().ToLower();
            consulta = consulta.Where(u => (u.Nombre + " " + u.Apellido).ToLower().Contains(texto) || u.Email.Contains(texto));
        }

        var encontrados = await consulta.AsNoTracking().Include(u => u.Roles).ToListAsync(cancellationToken);
        IEnumerable<UsuarioDto> items = await usuarios.MapearAsync(encontrados, cancellationToken);
        if (request.ConPlan is { } conPlan)
        {
            items = items.Where(u => (u.Plan is not null) == conPlan);
        }

        var lista = Ordenar(items, request.Orden, request.Direccion == "desc").ToList();
        var pagina = lista.Skip((request.Pagina - 1) * request.Tamanio).Take(request.Tamanio).ToList();
        return new Paginado<UsuarioDto>(pagina, lista.Count, request.Pagina, request.Tamanio);
    }

    private static IEnumerable<UsuarioDto> Ordenar(IEnumerable<UsuarioDto> items, string? orden, bool desc)
    {
        IOrderedEnumerable<UsuarioDto> ordenados = (orden?.ToLowerInvariant()) switch
        {
            "email" => desc ? items.OrderByDescending(u => u.Email) : items.OrderBy(u => u.Email),
            "alta" => desc ? items.OrderByDescending(u => u.FechaAlta) : items.OrderBy(u => u.FechaAlta),
            "ultimopesaje" => desc
                ? items.OrderByDescending(u => u.UltimoPesaje?.Fecha ?? DateOnly.MinValue)
                : items.OrderBy(u => u.UltimoPesaje?.Fecha ?? DateOnly.MaxValue),
            "adherencia" => desc
                ? items.OrderByDescending(u => u.Adherencia7d?.Pct ?? -1)
                : items.OrderBy(u => u.Adherencia7d?.Pct ?? 101),
            _ => desc
                ? items.OrderByDescending(u => u.Apellido, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(u => u.Nombre, StringComparer.CurrentCultureIgnoreCase)
                : items.OrderBy(u => u.Apellido, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.Nombre, StringComparer.CurrentCultureIgnoreCase)
        };
        return ordenados.ThenBy(u => u.Id);
    }
}

// ---------- Detalle ----------

public sealed record ObtenerUsuarioConsulta(Guid Id) : IRequest<Result<UsuarioDto>>;

public sealed class ObtenerUsuarioHandler(ServicioVisibilidad visibilidad, ServicioUsuarios usuarios)
    : IRequestHandler<ObtenerUsuarioConsulta, Result<UsuarioDto>>
{
    public async Task<Result<UsuarioDto>> Handle(ObtenerUsuarioConsulta request, CancellationToken cancellationToken)
    {
        var usuario = await visibilidad.GestionableAsync(request.Id, cancellationToken);
        return usuario is null ? ErroresUsuarios.NoEncontrado : await usuarios.MapearAsync(usuario, cancellationToken);
    }
}

// ---------- Altas ----------

public sealed record CrearProfeComando(string Nombre, string Apellido, string Email, string? Telefono) : IRequest<Result<AltaUsuarioDto>>;

public sealed class CrearProfeValidador : AbstractValidator<CrearProfeComando>
{
    public CrearProfeValidador()
    {
        RuleFor(x => x.Nombre).NombrePersona();
        RuleFor(x => x.Apellido).NombrePersona();
        RuleFor(x => x.Email).EmailValido();
        RuleFor(x => x.Telefono).Telefono();
    }
}

public sealed class CrearProfeHandler(
    IFormioDbContext db, IUsuarioActual actual, IHasherPassword hasher, IReloj reloj, ServicioUsuarios usuarios)
    : IRequestHandler<CrearProfeComando, Result<AltaUsuarioDto>>
{
    public async Task<Result<AltaUsuarioDto>> Handle(CrearProfeComando request, CancellationToken cancellationToken)
    {
        if (!actual.EsAdmin)
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Solo el admin crea profes.");
        }

        if (await ErroresUsuarios.EmailEnUsoAsync(db, request.Email, null, cancellationToken))
        {
            return ErroresUsuarios.EmailEnUso;
        }

        var temporal = Passwords.GenerarTemporal();
        var profe = Usuario.Alta(request.Nombre, request.Apellido, request.Email, request.Telefono, hasher.Hashear(temporal),
            RolUsuario.Profe, null, actual.Id, reloj.UtcAhora);
        db.Usuarios.Add(profe);
        await db.SaveChangesAsync(cancellationToken);
        return new AltaUsuarioDto(await usuarios.MapearAsync(profe, cancellationToken), temporal, null);
    }
}

public sealed record CrearAlumnoComando(
    string Nombre,
    string Apellido,
    string Email,
    string? Telefono,
    Guid? ProfeId,
    Guid? PlantillaId,
    DateOnly? FechaInicio) : IRequest<Result<AltaUsuarioDto>>;

public sealed class CrearAlumnoValidador : AbstractValidator<CrearAlumnoComando>
{
    public CrearAlumnoValidador()
    {
        RuleFor(x => x.Nombre).NombrePersona();
        RuleFor(x => x.Apellido).NombrePersona();
        RuleFor(x => x.Email).EmailValido();
        RuleFor(x => x.Telefono).Telefono();
        RuleFor(x => x.FechaInicio).NotNull().When(x => x.PlantillaId is not null)
            .WithMessage("Elegí la fecha de inicio del plan.");
    }
}

/// <summary>
/// Alta de alumno con su perfil (valores por defecto). El profe que lo crea queda a cargo; el admin elige un profe activo.
/// Con plantilla y fecha de inicio, le asigna el plan en el mismo paso (misma transacción).
/// </summary>
public sealed class CrearAlumnoHandler(
    IFormioDbContext db,
    IUsuarioActual actual,
    IHasherPassword hasher,
    IReloj reloj,
    ServicioUsuarios usuarios,
    IAsignadorPlanes asignador) : IRequestHandler<CrearAlumnoComando, Result<AltaUsuarioDto>>
{
    public async Task<Result<AltaUsuarioDto>> Handle(CrearAlumnoComando request, CancellationToken cancellationToken)
    {
        Guid profeId;
        if (actual.EsAdmin)
        {
            if (request.ProfeId is not { } elegido || !await ErroresUsuarios.EsProfeActivoAsync(db, elegido, cancellationToken))
            {
                return ErroresUsuarios.ProfeInvalido;
            }

            profeId = elegido;
        }
        else
        {
            profeId = actual.Id;
        }

        if (await ErroresUsuarios.EmailEnUsoAsync(db, request.Email, null, cancellationToken))
        {
            return ErroresUsuarios.EmailEnUso;
        }

        var temporal = Passwords.GenerarTemporal();
        var alumno = Usuario.Alta(request.Nombre, request.Apellido, request.Email, request.Telefono, hasher.Hashear(temporal),
            RolUsuario.Alumno, profeId, actual.Id, reloj.UtcAhora);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Usuarios.Add(alumno);
        await db.SaveChangesAsync(cancellationToken);
        db.Perfiles.Add(Domain.Entidades.Perfil.Crear(alumno.Id));
        await db.SaveChangesAsync(cancellationToken);

        PlanAsignadoDto? plan = null;
        if (request.PlantillaId is { } plantillaId)
        {
            var asignacion = await asignador.AsignarAsync(plantillaId, [alumno.Id], request.FechaInicio!.Value, cancellationToken);
            if (asignacion.EsFallido)
            {
                await transaccion.RollbackAsync(cancellationToken);
                return asignacion.Error;
            }

            plan = asignacion.Value.Single();
        }

        await transaccion.CommitAsync(cancellationToken);
        return new AltaUsuarioDto(await usuarios.MapearAsync(alumno, cancellationToken), temporal, plan);
    }
}

// ---------- Edición y estado ----------

public sealed record ActualizarUsuarioComando(Guid Id, string Nombre, string Apellido, string Email, string? Telefono)
    : IRequest<Result<UsuarioDto>>;

public sealed class ActualizarUsuarioValidador : AbstractValidator<ActualizarUsuarioComando>
{
    public ActualizarUsuarioValidador()
    {
        RuleFor(x => x.Nombre).NombrePersona();
        RuleFor(x => x.Apellido).NombrePersona();
        RuleFor(x => x.Email).EmailValido();
        RuleFor(x => x.Telefono).Telefono();
    }
}

public sealed class ActualizarUsuarioHandler(
    IFormioDbContext db, ServicioVisibilidad visibilidad, ServicioUsuarios usuarios, CacheEstadoUsuarios estados)
    : IRequestHandler<ActualizarUsuarioComando, Result<UsuarioDto>>
{
    public async Task<Result<UsuarioDto>> Handle(ActualizarUsuarioComando request, CancellationToken cancellationToken)
    {
        var usuario = await visibilidad.GestionableAsync(request.Id, cancellationToken);
        if (usuario is null)
        {
            return ErroresUsuarios.NoEncontrado;
        }

        var email = Usuario.Normalizar(request.Email);
        if (email != usuario.Email)
        {
            // El email del dueño sale de los secrets (se reescribe en cada arranque): no se cambia desde la API.
            if (await visibilidad.EsPropietarioAsync(usuario.Id, cancellationToken))
            {
                return Error.Conflicto(CodigosError.UsuarioProtegido, "El email del dueño se cambia en la configuración del servidor.");
            }

            if (await ErroresUsuarios.EmailEnUsoAsync(db, email, usuario.Id, cancellationToken))
            {
                return ErroresUsuarios.EmailEnUso;
            }

            usuario.ActualizarEmail(email);
        }

        usuario.ActualizarDatos(request.Nombre, request.Apellido, request.Telefono);
        await db.SaveChangesAsync(cancellationToken);
        estados.Invalidar(usuario.Id);
        return await usuarios.MapearAsync(usuario, cancellationToken);
    }
}

public sealed record CambiarEstadoUsuarioComando(Guid Id, bool Activo) : IRequest<Result<UsuarioDto>>;

/// <summary>Desactivar revoca todas sus sesiones (el login y el refresh responden 401 <c>USUARIO_DESACTIVADO</c>).</summary>
public sealed class CambiarEstadoUsuarioHandler(
    IFormioDbContext db,
    IUsuarioActual actual,
    IReloj reloj,
    ServicioVisibilidad visibilidad,
    ServicioUsuarios usuarios,
    CacheEstadoUsuarios estados) : IRequestHandler<CambiarEstadoUsuarioComando, Result<UsuarioDto>>
{
    public async Task<Result<UsuarioDto>> Handle(CambiarEstadoUsuarioComando request, CancellationToken cancellationToken)
    {
        var usuario = await visibilidad.GestionableAsync(request.Id, cancellationToken);
        if (usuario is null)
        {
            return ErroresUsuarios.NoEncontrado;
        }

        if (request.Activo)
        {
            usuario.Activar();
        }
        else
        {
            if (usuario.Id == actual.Id || await visibilidad.EsPropietarioAsync(usuario.Id, cancellationToken))
            {
                return Error.Conflicto(CodigosError.UsuarioProtegido, "Este usuario no se puede desactivar.");
            }

            usuario.Desactivar(reloj.UtcAhora);
            await usuarios.RevocarSesionesAsync(usuario.Id, reloj.UtcAhora, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        estados.Invalidar(usuario.Id);
        return await usuarios.MapearAsync(usuario, cancellationToken);
    }
}

public sealed record ResetearPasswordComando(Guid Id) : IRequest<Result<PasswordTemporalDto>>;

/// <summary>Genera otra contraseña temporal (se devuelve una sola vez) y cierra las sesiones abiertas.</summary>
public sealed class ResetearPasswordHandler(
    IFormioDbContext db,
    IUsuarioActual actual,
    IHasherPassword hasher,
    IReloj reloj,
    ServicioVisibilidad visibilidad,
    ServicioUsuarios usuarios,
    CacheEstadoUsuarios estados) : IRequestHandler<ResetearPasswordComando, Result<PasswordTemporalDto>>
{
    public async Task<Result<PasswordTemporalDto>> Handle(ResetearPasswordComando request, CancellationToken cancellationToken)
    {
        var usuario = await visibilidad.GestionableAsync(request.Id, cancellationToken);
        if (usuario is null)
        {
            return ErroresUsuarios.NoEncontrado;
        }

        if (usuario.Id == actual.Id || await visibilidad.EsPropietarioAsync(usuario.Id, cancellationToken))
        {
            return Error.Conflicto(CodigosError.UsuarioProtegido, "A este usuario no se le puede resetear la contraseña. Cambiala desde Mi cuenta.");
        }

        var temporal = Passwords.GenerarTemporal();
        usuario.ResetearPassword(hasher.Hashear(temporal));
        await usuarios.RevocarSesionesAsync(usuario.Id, reloj.UtcAhora, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        estados.Invalidar(usuario.Id);
        return new PasswordTemporalDto(temporal);
    }
}

public sealed record ReasignarProfeComando(Guid Id, Guid ProfeId) : IRequest<Result<UsuarioDto>>;

public sealed class ReasignarProfeHandler(IFormioDbContext db, IUsuarioActual actual, ServicioUsuarios usuarios)
    : IRequestHandler<ReasignarProfeComando, Result<UsuarioDto>>
{
    public async Task<Result<UsuarioDto>> Handle(ReasignarProfeComando request, CancellationToken cancellationToken)
    {
        if (!actual.EsAdmin)
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Solo el admin reasigna alumnos.");
        }

        var alumno = await db.Usuarios.Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.Id == request.Id && u.Roles.Any(r => r.Rol == RolUsuario.Alumno), cancellationToken);
        if (alumno is null)
        {
            return ErroresUsuarios.NoEncontrado;
        }

        if (!await ErroresUsuarios.EsProfeActivoAsync(db, request.ProfeId, cancellationToken))
        {
            return ErroresUsuarios.ProfeInvalido;
        }

        alumno.AsignarProfe(request.ProfeId);
        await db.SaveChangesAsync(cancellationToken);
        return await usuarios.MapearAsync(alumno, cancellationToken);
    }
}

internal static class ErroresUsuarios
{
    public static Error NoEncontrado => Error.NoEncontrado(CodigosError.UsuarioNoEncontrado, "No existe ese usuario.");

    public static Error EmailEnUso => Error.Conflicto(CodigosError.EmailEnUso, "Ya hay un usuario con ese email.");

    public static Error ProfeInvalido => Error.Validacion(CodigosError.ProfeInvalido, "Elegí un profe activo.",
        [new DetalleError("profeId", "Elegí un profe activo.")]);

    public static Task<bool> EmailEnUsoAsync(IFormioDbContext db, string email, Guid? excepto, CancellationToken ct)
    {
        var normalizado = Usuario.Normalizar(email);
        return db.Usuarios.AnyAsync(u => u.Email == normalizado && u.Id != excepto, ct);
    }

    public static Task<bool> EsProfeActivoAsync(IFormioDbContext db, Guid id, CancellationToken ct) =>
        db.Usuarios.AnyAsync(u => u.Id == id && u.Activo && u.Roles.Any(r => r.Rol == RolUsuario.Profe), ct);
}
