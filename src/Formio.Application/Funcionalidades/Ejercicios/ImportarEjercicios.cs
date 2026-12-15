using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Formio.Application.Funcionalidades.Ejercicios;

public sealed record ImportacionEncoladaDto(string JobId, bool YaEnCurso, string EstadoUrl);

/// <summary>
/// Encola la importación. Idempotente: si ya hay una encolada o corriendo devuelve esa (salvo <c>Forzar</c>); y la
/// importación en sí crea los ejercicios nuevos y actualiza los existentes, sin volver a subir imágenes ni traducir lo traducido.
/// </summary>
public sealed record EncolarImportacionEjerciciosComando(bool Forzar = false) : IRequest<Result<ImportacionEncoladaDto>>;

public sealed class EncolarImportacionEjerciciosHandler(IImportacionesEjercicios importaciones, IAlmacenObjetos almacen)
    : IRequestHandler<EncolarImportacionEjerciciosComando, Result<ImportacionEncoladaDto>>
{
    public const string RutaEstado = "/api/admin/ejercicios/importar/";

    public Task<Result<ImportacionEncoladaDto>> Handle(EncolarImportacionEjerciciosComando request, CancellationToken cancellationToken)
    {
        if (!almacen.EstaConfigurado)
        {
            return Task.FromResult<Result<ImportacionEncoladaDto>>(Error.NoDisponible(
                CodigosError.AlmacenamientoNoDisponible, "MinIO no está configurado: faltan MINIO_ENDPOINT, MINIO_ACCESS_KEY o MINIO_SECRET_KEY."));
        }

        if (!request.Forzar && importaciones.UltimoJobId() is { } ultimo && importaciones.Obtener(ultimo) is { EnCurso: true })
        {
            return Task.FromResult<Result<ImportacionEncoladaDto>>(new ImportacionEncoladaDto(ultimo, true, RutaEstado + ultimo));
        }

        var jobId = importaciones.Encolar();
        return Task.FromResult<Result<ImportacionEncoladaDto>>(new ImportacionEncoladaDto(jobId, false, RutaEstado + jobId));
    }
}

/// <summary>Estado de una importación; sin <c>JobId</c>, la última.</summary>
public sealed record ObtenerImportacionEjerciciosConsulta(string? JobId) : IRequest<Result<InfoImportacion>>;

public sealed class ObtenerImportacionEjerciciosHandler(IImportacionesEjercicios importaciones)
    : IRequestHandler<ObtenerImportacionEjerciciosConsulta, Result<InfoImportacion>>
{
    public Task<Result<InfoImportacion>> Handle(ObtenerImportacionEjerciciosConsulta request, CancellationToken cancellationToken)
    {
        var jobId = request.JobId ?? importaciones.UltimoJobId();
        var info = string.IsNullOrWhiteSpace(jobId) ? null : importaciones.Obtener(jobId);
        return Task.FromResult<Result<InfoImportacion>>(info is null
            ? Error.NoEncontrado(CodigosError.ImportacionNoEncontrada, "No existe esa importación de ejercicios.")
            : info);
    }
}

public sealed record ResumenImportacionDto(int Total, int Nuevos, int Actualizados, int ImagenesSubidas, int Traducidos, int SinTraducir, int Errores);

/// <summary>Lo ejecuta el job de Hangfire. <c>JobId</c> es para ir guardando el progreso.</summary>
public sealed record ImportarEjerciciosComando(string? JobId = null) : IRequest<Result<ResumenImportacionDto>>;

public sealed class ImportarEjerciciosHandler(
    IFormioDbContext db,
    IExerciseMediaProvider proveedor,
    IAlmacenObjetos almacen,
    IClienteIa ia,
    IEspera espera,
    IImportacionesEjercicios importaciones,
    IReloj reloj,
    ILogger<ImportarEjerciciosHandler> logger) : IRequestHandler<ImportarEjerciciosComando, Result<ResumenImportacionDto>>
{
    public const int TamanioLote = 25;

    private int total, procesados, nuevos, actualizados, imagenes, traducidos, errores;
    private Dictionary<string, Ejercicio> existentes = [];

    public async Task<Result<ResumenImportacionDto>> Handle(ImportarEjerciciosComando request, CancellationToken cancellationToken)
    {
        if (!almacen.EstaConfigurado)
        {
            return Error.NoDisponible(CodigosError.AlmacenamientoNoDisponible, "MinIO no está configurado.");
        }

        var jobId = request.JobId;
        Task Reportar(string etapa, CancellationToken _)
        {
            if (jobId is not null)
            {
                importaciones.Reportar(jobId, Progreso(etapa, SinTraducir()));
            }

            return Task.CompletedTask;
        }

        await Reportar("catalogo", cancellationToken);
        await almacen.PrepararBucketPublicoAsync(cancellationToken);
        var catalogo = await proveedor.ObtenerCatalogoAsync(cancellationToken);
        total = catalogo.Count;
        existentes = await db.Ejercicios
            .Where(e => e.Fuente == proveedor.Fuente)
            .ToDictionaryAsync(e => e.IdExterno, StringComparer.Ordinal, cancellationToken);

        var traductor = new TraductorEjercicios(ia, espera, reloj, logger, Reportar);
        foreach (var lote in catalogo.Chunk(TamanioLote))
        {
            var delLote = new List<Ejercicio>();
            foreach (var externo in lote)
            {
                try
                {
                    var ejercicio = Guardar(externo);
                    imagenes += await SubirImagenesAsync(ejercicio, externo, cancellationToken);
                    delLote.Add(ejercicio);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errores++;
                    logger.LogWarning(ex, "No se pudo importar el ejercicio {IdExterno}", externo.IdExterno);
                }

                procesados++;
            }

            await Reportar("traduciendo", cancellationToken);
            traducidos += await traductor.TraducirAsync(delLote, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await Reportar("ejercicios", cancellationToken);
        }

        var resumen = new ResumenImportacionDto(total, nuevos, actualizados, imagenes, traducidos, SinTraducir(), errores);
        await Reportar(traductor.CupoAgotado ? "terminadoSinCupoIa" : "terminado", cancellationToken);
        logger.LogInformation("Importación de ejercicios terminada ({Pedidos} pedidos de traducción): {@Resumen}", traductor.Pedidos, resumen);
        return resumen;
    }

    private Ejercicio Guardar(EjercicioExterno externo)
    {
        var datos = Mapear(externo);
        if (existentes.TryGetValue(externo.IdExterno, out var ejercicio))
        {
            ejercicio.Actualizar(datos, reloj.Ahora);
            actualizados++;
        }
        else
        {
            ejercicio = Ejercicio.Crear(datos, reloj.Ahora);
            db.Ejercicios.Add(ejercicio);
            existentes[externo.IdExterno] = ejercicio;
            nuevos++;
        }

        var nombrePlan = GlosarioEjercicios.NombrePlan(externo.IdExterno);
        if (nombrePlan is not null)
        {
            ejercicio.Traducir(nombrePlan, null);
        }

        return ejercicio;
    }

    private int SinTraducir() => existentes.Values.Count(TraductorEjercicios.NecesitaTraduccion);

    private ProgresoImportacion Progreso(string etapa, int sinTraducir) =>
        new(etapa, total, procesados, nuevos, actualizados, imagenes, traducidos, sinTraducir, errores, reloj.UtcAhora);

    private DatosEjercicio Mapear(EjercicioExterno externo)
    {
        var primario = externo.MusculosPrimarios.FirstOrDefault();
        return new DatosEjercicio(
            proveedor.Fuente,
            externo.IdExterno,
            externo.Nombre,
            primario,
            GlosarioEjercicios.Musculo(primario),
            externo.MusculosSecundarios.Count == 0 ? null : string.Join(',', externo.MusculosSecundarios),
            externo.Equipamiento,
            GlosarioEjercicios.Equipamiento(externo.Equipamiento),
            externo.Nivel,
            externo.Categoria,
            externo.Mecanica,
            externo.Instrucciones.Count == 0 ? null : string.Join('\n', externo.Instrucciones));
    }

    private async Task<int> SubirImagenesAsync(Ejercicio ejercicio, EjercicioExterno externo, CancellationToken ct)
    {
        var subidas = 0;
        var claves = new string?[2];
        for (var i = 0; i < Math.Min(2, externo.Imagenes.Count); i++)
        {
            var clave = $"{proveedor.Fuente}/{externo.IdExterno}/{i}.jpg";
            if (ejercicio.ImagenKey(i) != clave || !await almacen.ExisteAsync(clave, ct))
            {
                await using var contenido = await proveedor.DescargarImagenAsync(externo.Imagenes[i], ct);
                await almacen.SubirAsync(clave, contenido, "image/jpeg", ct);
                subidas++;
            }

            claves[i] = clave;
        }

        ejercicio.AsignarImagenes(claves[0], claves[1]);
        return subidas;
    }
}
