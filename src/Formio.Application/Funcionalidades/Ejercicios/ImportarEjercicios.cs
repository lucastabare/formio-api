using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Formio.Application.Funcionalidades.Ejercicios;

public sealed record ImportacionEncoladaDto(string JobId);

public sealed record EncolarImportacionEjerciciosComando : IRequest<Result<ImportacionEncoladaDto>>;

public sealed class EncolarImportacionEjerciciosHandler(IProgramadorJobs programador, IAlmacenObjetos almacen)
    : IRequestHandler<EncolarImportacionEjerciciosComando, Result<ImportacionEncoladaDto>>
{
    public Task<Result<ImportacionEncoladaDto>> Handle(EncolarImportacionEjerciciosComando request, CancellationToken cancellationToken)
    {
        if (!almacen.EstaConfigurado)
        {
            return Task.FromResult<Result<ImportacionEncoladaDto>>(Error.NoDisponible(
                CodigosError.AlmacenamientoNoDisponible, "MinIO no está configurado: faltan MINIO_ENDPOINT, MINIO_ACCESS_KEY o MINIO_SECRET_KEY."));
        }

        return Task.FromResult<Result<ImportacionEncoladaDto>>(new ImportacionEncoladaDto(programador.EncolarImportacionEjercicios()));
    }
}

public sealed record ResumenImportacionDto(int Total, int Nuevos, int Actualizados, int ImagenesSubidas, int Traducidos, int Errores);

public sealed record ImportarEjerciciosComando : IRequest<Result<ResumenImportacionDto>>;

public sealed class ImportarEjerciciosHandler(
    IFormioDbContext db,
    IExerciseMediaProvider proveedor,
    IAlmacenObjetos almacen,
    IClienteIa ia,
    IReloj reloj,
    ILogger<ImportarEjerciciosHandler> logger) : IRequestHandler<ImportarEjerciciosComando, Result<ResumenImportacionDto>>
{
    public const int TamanioLote = 25;

    public async Task<Result<ResumenImportacionDto>> Handle(ImportarEjerciciosComando request, CancellationToken cancellationToken)
    {
        if (!almacen.EstaConfigurado)
        {
            return Error.NoDisponible(CodigosError.AlmacenamientoNoDisponible, "MinIO no está configurado.");
        }

        await almacen.PrepararBucketPublicoAsync(cancellationToken);
        var catalogo = await proveedor.ObtenerCatalogoAsync(cancellationToken);
        var existentes = await db.Ejercicios
            .Where(e => e.Fuente == proveedor.Fuente)
            .ToDictionaryAsync(e => e.IdExterno, StringComparer.Ordinal, cancellationToken);

        int nuevos = 0, actualizados = 0, imagenes = 0, traducidos = 0, errores = 0;
        var pendientes = new List<Ejercicio>();

        foreach (var lote in catalogo.Chunk(TamanioLote))
        {
            foreach (var externo in lote)
            {
                try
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

                    imagenes += await SubirImagenesAsync(ejercicio, externo, cancellationToken);

                    if (ejercicio.NombreEs is null || (ejercicio.InstruccionesEs is null && ejercicio.Instrucciones is not null))
                    {
                        pendientes.Add(ejercicio);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errores++;
                    logger.LogWarning(ex, "No se pudo importar el ejercicio {IdExterno}", externo.IdExterno);
                }
            }

            traducidos += await TraducirAsync(pendientes, cancellationToken);
            pendientes.Clear();
            await db.SaveChangesAsync(cancellationToken);
        }

        var resumen = new ResumenImportacionDto(catalogo.Count, nuevos, actualizados, imagenes, traducidos, errores);
        logger.LogInformation("Importación de ejercicios terminada: {@Resumen}", resumen);
        return resumen;
    }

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

    private async Task<int> TraducirAsync(IReadOnlyList<Ejercicio> pendientes, CancellationToken ct)
    {
        if (pendientes.Count == 0 || !ia.EstaConfigurado)
        {
            return 0;
        }

        var textos = new List<string>();
        foreach (var ejercicio in pendientes)
        {
            textos.Add(ejercicio.Nombre);
            textos.Add(ejercicio.Instrucciones ?? string.Empty);
        }

        var resultado = await ia.TraducirAsync(textos, ct);
        if (resultado.EsFallido || resultado.Value.Count != textos.Count)
        {
            logger.LogWarning("No se pudieron traducir {Cantidad} ejercicios: {Error}", pendientes.Count, resultado.Error.Mensaje);
            return 0;
        }

        for (var i = 0; i < pendientes.Count; i++)
        {
            var ejercicio = pendientes[i];
            ejercicio.Traducir(
                ejercicio.NombreEs is null ? resultado.Value[2 * i] : null,
                ejercicio.Instrucciones is null ? null : resultado.Value[(2 * i) + 1]);
        }

        return pendientes.Count;
    }
}
