using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Comportamientos;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Asignacion;
using Formio.Application.Funcionalidades.Cinta;
using Formio.Application.Funcionalidades.Coach;
using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Application.Funcionalidades.Entrenamientos;
using Formio.Application.Funcionalidades.Perfil;
using Formio.Application.Funcionalidades.Plan;
using Formio.Application.Funcionalidades.Plantillas;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Application.Funcionalidades.Seguimiento;
using Formio.Application.Funcionalidades.Usuarios;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

        services.AddSingleton<LimitadorIntentosLogin>();
        services.AddSingleton<CacheEstadoUsuarios>();
        services.AddScoped<ContextoUsuario>();
        services.AddScoped<IUsuarioActual>(sp => sp.GetRequiredService<ContextoUsuario>());
        services.AddScoped<ServicioVisibilidad>();
        services.AddScoped<ServicioUsuarios>();
        services.AddScoped<ResumenAlumnos>();
        services.AddScoped<EjecutorComoAlumno>();
        services.TryAddSingleton(new OpcionesCoach());
        services.AddScoped<ServicioEdicionEjercicios>();
        services.AddScoped<IAsignadorPlanes, AsignadorPlanes>();
        services.AddScoped<MapeadorArbol>();
        services.AddScoped<ServicioPlantillas>();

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
