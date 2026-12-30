using FluentValidation;

namespace Formio.Application.Comunes;

public static class ReglasPersona
{
    private static readonly System.Text.RegularExpressions.Regex FormatoTelefono = new(@"^[+\d][\d\s-]*$");

    public static IRuleBuilderOptions<T, string> NombrePersona<T>(this IRuleBuilder<T, string> regla) =>
        regla.NotEmpty().WithMessage("Completá este dato.")
            .MaximumLength(60).WithMessage("Puede tener hasta 60 caracteres.");

    public static IRuleBuilderOptions<T, string?> Telefono<T>(this IRuleBuilder<T, string?> regla) =>
        regla.MaximumLength(30).WithMessage("El teléfono puede tener hasta 30 caracteres.")
            .Must(t => string.IsNullOrWhiteSpace(t) || FormatoTelefono.IsMatch(t))
            .WithMessage("El teléfono solo puede tener +, números, espacios y guiones.");

    public static IRuleBuilderOptions<T, string> EmailValido<T>(this IRuleBuilder<T, string> regla) =>
        regla.NotEmpty().WithMessage("Ingresá el email.")
            .MaximumLength(256)
            .EmailAddress().WithMessage("El email no es válido.");
}
