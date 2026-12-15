using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Entidades;
using Formio.Infrastructure.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Formio.Infrastructure.Arranque;

public sealed class SembradorPropietario(
    IServiceScopeFactory fabrica,
    IConfiguration configuracion,
    ILogger<SembradorPropietario> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var alcance = fabrica.CreateAsyncScope();
        var servicios = alcance.ServiceProvider;
        await SembrarAsync(
            servicios.GetRequiredService<IFormioDbContext>(),
            servicios.GetRequiredService<IHasherPassword>(),
            servicios.GetRequiredService<IReloj>(),
            Secretos.Leer(configuracion, Secretos.OwnerEmail)!,
            Secretos.Leer(configuracion, Secretos.OwnerPassword)!,
            cancellationToken);

        var perfil = await servicios.GetRequiredService<IFormioDbContext>().PerfilAsync(cancellationToken);
        servicios.GetRequiredService<IProgramadorJobs>().ProgramarRecordatorios(perfil!);
        logger.LogInformation("Dueño y jobs de recordatorios listos");

        await PrepararBucketAsync(servicios.GetRequiredService<IAlmacenObjetos>(), cancellationToken);
    }

    /// <summary>
    /// El bucket público de imágenes lo crea el servicio formio-minio-init del compose; la API lo asegura también
    /// al arrancar para no depender del orden de los contenedores. Si MinIO no responde, la API arranca igual.
    /// </summary>
    private async Task PrepararBucketAsync(IAlmacenObjetos almacen, CancellationToken ct)
    {
        if (!almacen.EstaConfigurado)
        {
            logger.LogWarning("MinIO no está configurado: el catálogo de ejercicios queda sin imágenes");
            return;
        }

        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(15));
            await almacen.PrepararBucketPublicoAsync(limite.Token);
            logger.LogInformation("Bucket de imágenes listo con lectura pública");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "No se pudo preparar el bucket de imágenes; se reintenta al importar ejercicios");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public static async Task SembrarAsync(
        IFormioDbContext db, IHasherPassword hasher, IReloj reloj, string email, string password, CancellationToken ct)
    {
        // Hay un solo usuario: si ya existe (aunque el secret cambie de email) se actualiza, nunca se crea otro.
        var usuario = await db.Usuarios.OrderBy(u => u.FechaCreacion).FirstOrDefaultAsync(ct);
        if (usuario is null)
        {
            usuario = Usuario.Crear(email, hasher.Hashear(password), reloj.UtcAhora);
            db.Usuarios.Add(usuario);

            // El usuario se guarda antes de crear su perfil (Perfiles.UsuarioId → Usuarios.Id).
            await db.SaveChangesAsync(ct);
        }
        else
        {
            if (usuario.Email != Usuario.Normalizar(email))
            {
                usuario.ActualizarEmail(email);
            }

            if (!hasher.Verificar(password, usuario.PasswordHash))
            {
                usuario.ActualizarPassword(hasher.Hashear(password));
            }
        }

        if (!await db.Perfiles.AnyAsync(p => p.UsuarioId == usuario.Id, ct))
        {
            db.Perfiles.Add(Perfil.Crear(usuario.Id));
        }

        await db.SaveChangesAsync(ct);
    }
}
