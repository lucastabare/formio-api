using System.Reflection;
using Formio.Domain.Comunes;

namespace Formio.Application.Comunes;

public static class FabricaResultado
{
    private static readonly MethodInfo FalloGenerico = typeof(Result)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .First(m => m.Name == nameof(Result.Fallo) && m.IsGenericMethodDefinition);

    public static TResponse Fallo<TResponse>(Error error)
    {
        var tipo = typeof(TResponse);

        if (tipo == typeof(Result))
        {
            return (TResponse)(object)Result.Fallo(error);
        }

        if (tipo.IsGenericType && tipo.GetGenericTypeDefinition() == typeof(Result<>))
        {
            var cerrado = FalloGenerico.MakeGenericMethod(tipo.GetGenericArguments()[0]);
            return (TResponse)cerrado.Invoke(null, [error])!;
        }

        throw new InvalidOperationException(
            $"El tipo de respuesta {tipo.Name} no deriva de Result y no puede transportar un error de pipeline.");
    }
}
