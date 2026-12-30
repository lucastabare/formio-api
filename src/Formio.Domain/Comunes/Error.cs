namespace Formio.Domain.Comunes;

public sealed record Error(string Codigo, string Mensaje, TipoError Tipo, IReadOnlyList<DetalleError> Detalles)
{
    public static readonly Error Ninguno = new(string.Empty, string.Empty, TipoError.Interno, []);

    public static Error Validacion(string codigo, string mensaje, IReadOnlyList<DetalleError>? detalles = null) =>
        new(codigo, mensaje, TipoError.Validacion, detalles ?? []);

    public static Error NoEncontrado(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.NoEncontrado, []);

    public static Error Conflicto(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.Conflicto, []);

    public static Error NoAutorizado(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.NoAutorizado, []);

    public static Error Prohibido(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.Prohibido, []);

    public static Error NoDisponible(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.NoDisponible, []);

    public static Error DemasiadasSolicitudes(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.DemasiadasSolicitudes, []);

    public static Error Interno(string codigo, string mensaje) =>
        new(codigo, mensaje, TipoError.Interno, []);
}
