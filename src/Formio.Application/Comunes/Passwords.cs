using System.Security.Cryptography;
using FluentValidation;

namespace Formio.Application.Comunes;

public static class Passwords
{
    /// <summary>Sin caracteres ambiguos: ni 0/O/o ni 1/l/I/i.</summary>
    public const string Alfabeto = "ABCDEFGHJKMNPQRSTUVWXYZabcdefghjkmnpqrstuvwxyz23456789";
    public const int LargoTemporal = 12;

    /// <summary>12 caracteres del alfabeto sin ambiguos, con al menos una minúscula, una mayúscula y un número.</summary>
    public static string GenerarTemporal()
    {
        while (true)
        {
            var caracteres = new char[LargoTemporal];
            for (var i = 0; i < caracteres.Length; i++)
            {
                caracteres[i] = Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)];
            }

            var temporal = new string(caracteres);
            if (temporal.Any(char.IsLower) && temporal.Any(char.IsUpper) && temporal.Any(char.IsDigit))
            {
                return temporal;
            }
        }
    }

    /// <summary>Reglas de una contraseña elegida por el usuario: 8–128, al menos una letra y un número.</summary>
    public static IRuleBuilderOptions<T, string> PasswordValida<T>(this IRuleBuilder<T, string> regla) =>
        regla.NotEmpty().WithMessage("Ingresá la contraseña nueva.")
            .MinimumLength(8).WithMessage("La contraseña tiene que tener al menos 8 caracteres.")
            .MaximumLength(128).WithMessage("La contraseña puede tener hasta 128 caracteres.")
            .Must(p => p.Any(char.IsLetter)).WithMessage("La contraseña tiene que tener al menos una letra.")
            .Must(p => p.Any(char.IsDigit)).WithMessage("La contraseña tiene que tener al menos un número.");
}
