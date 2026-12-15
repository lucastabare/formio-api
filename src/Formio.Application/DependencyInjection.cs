using FluentValidation;
using Formio.Application.Comunes.Comportamientos;
using Formio.Application.Funcionalidades.Cinta;
using Formio.Application.Funcionalidades.Coach;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Recordatorios;
using Microsoft.Extensions.DependencyInjection;

namespace Formio.Application;

public static class DependencyInjection
{
    public static IServiceCollection AgregarApplication(this IServiceCollection services)
    {
        var ensamblado = typeof(DependencyInjection).Assembly;
        services.AddMediatR(c =>
        {
            c.RegisterServicesFromAssembly(ensamblado);
            c.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(ensamblado, ServiceLifetime.Scoped, includeInternalTypes: true);

        services.AddScoped<ServicioRutinaDelDia>();
        services.AddScoped<ServicioRecordatorios>();
        services.AddScoped<ServicioRacha>();
        services.AddScoped<ServicioCinta>();
        services.AddScoped<ServicioActividad>();
        services.AddScoped<ServicioPesosPerfil>();
        services.AddScoped<ConstructorContextoCoach>();
        return services;
    }
}
