using FluentValidation;
using Formio.Domain.Comunes;
using MediatR;

namespace Formio.Application.Comunes.Comportamientos;

public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validadores)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var lista = validadores as IReadOnlyCollection<IValidator<TRequest>> ?? validadores.ToList();
        if (lista.Count == 0)
        {
            return await next(cancellationToken);
        }

        var contexto = new ValidationContext<TRequest>(request);
        var resultados = await Task.WhenAll(lista.Select(v => v.ValidateAsync(contexto, cancellationToken)));
        var fallas = resultados
            .SelectMany(r => r.Errors)
            .Where(f => f is not null)
            .Select(f => new DetalleError(ACamelCase(f.PropertyName), f.ErrorMessage))
            .ToList();

        if (fallas.Count == 0)
        {
            return await next(cancellationToken);
        }

        return FabricaResultado.Fallo<TResponse>(
            Error.Validacion(CodigosError.Validacion, "La solicitud contiene errores de validación.", fallas));
    }

    private static string ACamelCase(string propiedad)
    {
        var partes = propiedad.Split('.');
        for (var i = 0; i < partes.Length; i++)
        {
            if (partes[i].Length > 0 && char.IsUpper(partes[i][0]))
            {
                partes[i] = char.ToLowerInvariant(partes[i][0]) + partes[i][1..];
            }
        }

        return string.Join('.', partes);
    }
}
