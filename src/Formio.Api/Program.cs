using Formio.Api.Configuracion;
using Formio.Api.Middlewares;
using Formio.Api.Modelos;
using Formio.Application;
using Formio.Domain.Comunes;
using Formio.Infrastructure;
using Formio.Infrastructure.Configuracion;
using Formio.Infrastructure.Seguridad;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

var faltantes = Secretos.Faltantes(builder.Configuration);
if (faltantes.Count > 0)
{
    throw new InvalidOperationException("Configuración incompleta: " + string.Join("; ", faltantes) + ".");
}

builder.Services
    .AgregarApplication()
    .AgregarInfrastructure(builder.Configuration);

// DataProtection: en el contenedor las keys van a /app/keys (volumen /opt/formio/keys del VPS) para que sobrevivan a
// cada deploy. Sin directorio configurado (desarrollo) queda el default de ASP.NET.
var directorioKeys = builder.Configuration["DataProtection:Directorio"];
if (!string.IsNullOrWhiteSpace(directorioKeys))
{
    builder.Services.AddDataProtection()
        .SetApplicationName("formio-api")
        .PersistKeysToFileSystem(Directory.CreateDirectory(directorioKeys));

    // En Linux no hay cifrado de keys en reposo sin un certificado; el directorio es del usuario del contenedor y
    // tiene permisos 700 en el VPS. La API no usa cookies ni antiforgery: las keys no protegen datos de negocio.
    builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager", LogLevel.Error);
}

builder.Services.AddControllers().AddJsonOptions(o => ConfiguracionJson.Aplicar(o.JsonSerializerOptions));
builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(o => o.InvalidModelStateResponseFactory = contexto =>
{
    var detalles = contexto.ModelState
        .Where(e => e.Value?.Errors.Count > 0)
        .SelectMany(e => e.Value!.Errors.Select(x => new ApiErrorDetalle(
            e.Key.TrimStart('$', '.'),
            string.IsNullOrWhiteSpace(x.ErrorMessage) ? "Valor inválido." : x.ErrorMessage)))
        .ToList();
    return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(ApiResponse.Fallida(
        new ApiError(CodigosError.Validacion, "La solicitud contiene errores de validación.", detalles),
        contexto.HttpContext.TraceIdentifier));
});

builder.Services.AgregarSeguridadApi(new OpcionesJwt { Secreto = Secretos.Leer(builder.Configuration, Secretos.JwtSecret)! });

builder.Services.AddHealthChecks().AddCheck<ChequeoBaseDatos>("mysql", tags: ["ready"]);

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();
}

var app = builder.Build();

app.UseMiddleware<ManejadorExcepcionesMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

app.UseWhen(
    contexto => !(app.Environment.IsDevelopment() && contexto.Request.Path.StartsWithSegments("/swagger")),
    rama => rama.UseMiddleware<ApiKeyMiddleware>(Secretos.Leer(app.Configuration, Secretos.ApiKey)!));

app.UsarSeguridadApi();
app.MapControllers();

app.Run();

public partial class Program;
