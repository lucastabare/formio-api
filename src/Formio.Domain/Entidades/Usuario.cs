using Formio.Domain.Comunes;
using Formio.Domain.Enums;

namespace Formio.Domain.Entidades;

public sealed class Usuario : Entidad
{
    private readonly List<UsuarioRol> _roles = [];

    private Usuario()
    {
    }

    public string Email { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public string Apellido { get; private set; } = string.Empty;

    public string? Telefono { get; private set; }

    public bool Activo { get; private set; } = true;

    /// <summary>Contraseña temporal sin cambiar: solo puede cambiarla (y ver sus datos o cerrar sesión).</summary>
    public bool DebeCambiarPassword { get; private set; }

    /// <summary>Profe a cargo (solo alumnos).</summary>
    public Guid? ProfeId { get; private set; }

    public Guid? CreadoPorId { get; private set; }

    /// <summary>Fecha de alta (UTC).</summary>
    public DateTime FechaCreacion { get; private set; }

    public DateTime? FechaUltimoLogin { get; private set; }

    public DateTime? FechaDesactivacion { get; private set; }

    public IReadOnlyList<UsuarioRol> Roles => _roles;

    public string NombreCompleto => $"{Nombre} {Apellido}".Trim();

    public bool TieneRol(RolUsuario rol) => _roles.Any(r => r.Rol == rol);

    /// <summary>Usuario sin datos personales (el dueño del seed): el nombre sale del email.</summary>
    public static Usuario Crear(string email, string passwordHash, DateTime ahoraUtc)
    {
        var normalizado = Normalizar(email);
        return new Usuario
        {
            Email = normalizado,
            PasswordHash = passwordHash,
            Nombre = NombreDesdeEmail(normalizado),
            FechaCreacion = ahoraUtc
        };
    }

    /// <summary>Alta desde la gestión: con contraseña temporal que hay que cambiar en el primer ingreso.</summary>
    public static Usuario Alta(
        string nombre,
        string apellido,
        string email,
        string? telefono,
        string passwordTemporalHash,
        RolUsuario rol,
        Guid? profeId,
        Guid? creadoPorId,
        DateTime ahoraUtc)
    {
        var usuario = new Usuario
        {
            Email = Normalizar(email),
            PasswordHash = passwordTemporalHash,
            Nombre = nombre.Trim(),
            Apellido = apellido.Trim(),
            Telefono = LimpiarTelefono(telefono),
            DebeCambiarPassword = true,
            ProfeId = rol == RolUsuario.Alumno ? profeId : null,
            CreadoPorId = creadoPorId,
            FechaCreacion = ahoraUtc
        };
        usuario.AgregarRol(rol);
        return usuario;
    }

    public void AgregarRol(RolUsuario rol)
    {
        if (!TieneRol(rol))
        {
            _roles.Add(new UsuarioRol(Id, rol));
        }
    }

    public void ActualizarDatos(string nombre, string apellido, string? telefono)
    {
        Nombre = nombre.Trim();
        Apellido = apellido.Trim();
        Telefono = LimpiarTelefono(telefono);
    }

    public void ActualizarEmail(string email) => Email = Normalizar(email);

    /// <summary>Cambio de contraseña del propio usuario: deja de ser temporal.</summary>
    public void ActualizarPassword(string passwordHash)
    {
        PasswordHash = passwordHash;
        DebeCambiarPassword = false;
    }

    /// <summary>Reseteo desde la gestión: queda una temporal que hay que cambiar.</summary>
    public void ResetearPassword(string passwordTemporalHash)
    {
        PasswordHash = passwordTemporalHash;
        DebeCambiarPassword = true;
    }

    public void AsignarProfe(Guid? profeId) => ProfeId = profeId;

    public void Desactivar(DateTime ahoraUtc)
    {
        if (!Activo)
        {
            return;
        }

        Activo = false;
        FechaDesactivacion = ahoraUtc;
    }

    public void Activar()
    {
        Activo = true;
        FechaDesactivacion = null;
    }

    public void RegistrarLogin(DateTime ahoraUtc) => FechaUltimoLogin = ahoraUtc;

    public static string Normalizar(string email) => email.Trim().ToLowerInvariant();

    public static string NombreDesdeEmail(string email)
    {
        var local = email.Split('@')[0];
        return local.Length > 60 ? local[..60] : local;
    }

    private static string? LimpiarTelefono(string? telefono) =>
        string.IsNullOrWhiteSpace(telefono) ? null : telefono.Trim();
}

/// <summary>Un rol de un usuario (tabla <c>UsuarioRoles</c>, PK UsuarioId + RolId).</summary>
public sealed class UsuarioRol
{
    private UsuarioRol()
    {
    }

    internal UsuarioRol(Guid usuarioId, RolUsuario rol)
    {
        UsuarioId = usuarioId;
        Rol = rol;
    }

    public Guid UsuarioId { get; private set; }

    public RolUsuario Rol { get; private set; }
}

/// <summary>Catálogo fijo de roles (tabla <c>Roles</c>): existe para la FK de <c>UsuarioRoles</c>.</summary>
public sealed class Rol
{
    private Rol()
    {
    }

    public Rol(RolUsuario id, string nombre)
    {
        Id = id;
        Nombre = nombre;
    }

    public RolUsuario Id { get; private set; }

    public string Nombre { get; private set; } = string.Empty;

    public static IReadOnlyList<Rol> Todos() =>
    [
        new(RolUsuario.Admin, "admin"),
        new(RolUsuario.Profe, "profe"),
        new(RolUsuario.Alumno, "alumno")
    ];
}
