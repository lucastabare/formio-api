using System.Security.Cryptography;
using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Ejercicios;

/// <summary>Cuerpo de alta y edición de un ejercicio (<c>EjercicioInput</c> en el contrato).</summary>
public interface IEjercicioInput
{
    string Nombre { get; }
    string? GrupoMuscular { get; }
    IReadOnlyList<string>? MusculosSecundarios { get; }
    string? Equipamiento { get; }
    string? Instrucciones { get; }
}

internal static class ExtensionesEjercicioInput
{
    public static DatosEjercicioManual Datos(this IEjercicioInput i) =>
        new(i.Nombre, i.GrupoMuscular, i.MusculosSecundarios ?? [], i.Equipamiento, i.Instrucciones);
}

public abstract class ReglasEjercicio<T> : AbstractValidator<T> where T : IEjercicioInput
{
    protected ReglasEjercicio()
    {
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("Completá el nombre.")
            .Length(2, 200).WithMessage("El nombre tiene que tener entre 2 y 200 caracteres.");
        RuleFor(x => x.GrupoMuscular).MaximumLength(60);
        RuleFor(x => x.Equipamiento).MaximumLength(60);
        RuleFor(x => x.Instrucciones).MaximumLength(5000);
        RuleFor(x => x.MusculosSecundarios).Must(m => m is null || m.Count <= 10).WithMessage("Hasta 10 músculos secundarios.")
            .Must(m => (Ejercicio.UnirMusculos(m ?? [])?.Length ?? 0) <= 300).WithMessage("Los músculos secundarios son demasiado largos.");
        RuleForEach(x => x.MusculosSecundarios).NotEmpty().MaximumLength(40)
            .Must(m => !m.Contains(',')).WithMessage("Cada músculo va por separado (sin comas).");
    }
}

public sealed record CrearEjercicioComando(
    string Nombre,
    string? GrupoMuscular,
    IReadOnlyList<string>? MusculosSecundarios,
    string? Equipamiento,
    string? Instrucciones) : IRequest<Result<EjercicioDto>>, IEjercicioInput;

public sealed class CrearEjercicioValidador : ReglasEjercicio<CrearEjercicioComando>;

/// <summary>El admin crea ejercicios globales; el profe, propios (los ven él y sus alumnos).</summary>
public sealed class CrearEjercicioHandler(IFormioDbContext db, IUsuarioActual actual, IReloj reloj, ISender mediador)
    : IRequestHandler<CrearEjercicioComando, Result<EjercicioDto>>
{
    public async Task<Result<EjercicioDto>> Handle(CrearEjercicioComando request, CancellationToken cancellationToken)
    {
        if (!actual.EsAdmin && !actual.EsProfe)
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Solo profes y admins cargan ejercicios.");
        }

        var origen = actual.EsAdmin ? OrigenEjercicio.Global : OrigenEjercicio.Propio;
        var ejercicio = Ejercicio.CrearManual(origen, actual.Id, request.Datos(), reloj.UtcAhora);
        db.Ejercicios.Add(ejercicio);
        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerEjercicioConsulta(ejercicio.Id), cancellationToken);
    }
}

public sealed record EditarEjercicioComando(
    Guid Id,
    string Nombre,
    string? GrupoMuscular,
    IReadOnlyList<string>? MusculosSecundarios,
    string? Equipamiento,
    string? Instrucciones) : IRequest<Result<EjercicioDto>>, IEjercicioInput;

public sealed class EditarEjercicioValidador : ReglasEjercicio<EditarEjercicioComando>;

/// <summary>Edita uno global o propio; de los del catálogo (solo admin) corrige los textos en español.</summary>
public sealed class EditarEjercicioHandler(IFormioDbContext db, ServicioEdicionEjercicios edicion, IReloj reloj, ISender mediador)
    : IRequestHandler<EditarEjercicioComando, Result<EjercicioDto>>
{
    public async Task<Result<EjercicioDto>> Handle(EditarEjercicioComando request, CancellationToken cancellationToken)
    {
        var editable = await edicion.EditableAsync(request.Id, cancellationToken);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        var ejercicio = editable.Value;
        if (ejercicio.Origen == OrigenEjercicio.Catalogo)
        {
            ejercicio.Corregir(request.Datos(), reloj.UtcAhora);
        }
        else
        {
            ejercicio.EditarManual(request.Datos(), reloj.UtcAhora);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerEjercicioConsulta(ejercicio.Id), cancellationToken);
    }
}

public sealed record SubirImagenEjercicioComando(Guid Id, int Numero, Stream Contenido, long Largo) : IRequest<Result<EjercicioDto>>;

/// <summary>
/// Sube la imagen 1 o 2 de un ejercicio global o propio: jpg, png o webp (por contenido), hasta 2 MB, redimensionada a
/// 800 px de lado mayor y guardada en JPEG con una clave nueva (así no queda cacheada la anterior).
/// </summary>
public sealed class SubirImagenEjercicioHandler(
    IFormioDbContext db,
    ServicioEdicionEjercicios edicion,
    IProcesadorImagenes procesador,
    IAlmacenObjetos almacen,
    IReloj reloj,
    ISender mediador) : IRequestHandler<SubirImagenEjercicioComando, Result<EjercicioDto>>
{
    public const long MaximoBytes = 2 * 1024 * 1024;

    public async Task<Result<EjercicioDto>> Handle(SubirImagenEjercicioComando request, CancellationToken cancellationToken)
    {
        if (request.Numero is not (1 or 2))
        {
            return Error.Validacion(CodigosError.ImagenInvalida, "La imagen es la 1 o la 2.");
        }

        var editable = await edicion.EditableAsync(request.Id, cancellationToken, soloManuales: true);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        if (request.Largo <= 0 || request.Largo > MaximoBytes)
        {
            return Error.Validacion(CodigosError.ImagenInvalida, "La imagen tiene que pesar hasta 2 MB.");
        }

        if (!almacen.EstaConfigurado)
        {
            return Error.NoDisponible(CodigosError.AlmacenamientoNoDisponible, "El almacenamiento de imágenes no está disponible.");
        }

        var jpeg = await procesador.NormalizarAsync(request.Contenido, cancellationToken);
        if (jpeg is null)
        {
            return Error.Validacion(CodigosError.ImagenInvalida, "La imagen tiene que ser jpg, png o webp.");
        }

        var ejercicio = editable.Value;
        var clave = $"formio/{ejercicio.Id:N}/{request.Numero}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}.jpg";
        using (var stream = new MemoryStream(jpeg, writable: false))
        {
            await almacen.SubirAsync(clave, stream, "image/jpeg", cancellationToken);
        }

        ejercicio.CambiarImagen(request.Numero, clave, reloj.UtcAhora);
        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerEjercicioConsulta(ejercicio.Id), cancellationToken);
    }
}

public sealed record QuitarImagenEjercicioComando(Guid Id, int Numero) : IRequest<Result<EjercicioDto>>;

public sealed class QuitarImagenEjercicioHandler(IFormioDbContext db, ServicioEdicionEjercicios edicion, IReloj reloj, ISender mediador)
    : IRequestHandler<QuitarImagenEjercicioComando, Result<EjercicioDto>>
{
    public async Task<Result<EjercicioDto>> Handle(QuitarImagenEjercicioComando request, CancellationToken cancellationToken)
    {
        if (request.Numero is not (1 or 2))
        {
            return Error.Validacion(CodigosError.ImagenInvalida, "La imagen es la 1 o la 2.");
        }

        var editable = await edicion.EditableAsync(request.Id, cancellationToken, soloManuales: true);
        if (editable.EsFallido)
        {
            return editable.Error;
        }

        editable.Value.CambiarImagen(request.Numero, null, reloj.UtcAhora);
        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerEjercicioConsulta(request.Id), cancellationToken);
    }
}

/// <summary>Ejercicio que el usuario actual puede editar: 404 si no lo ve, 403 si lo ve pero no es suyo.</summary>
public sealed class ServicioEdicionEjercicios(IFormioDbContext db, IUsuarioActual actual, ServicioVisibilidad visibilidad)
{
    public async Task<Result<Ejercicio>> EditableAsync(Guid id, CancellationToken ct, bool soloManuales = false)
    {
        var ejercicio = await db.Ejercicios.FirstOrDefaultAsync(e => e.Id == id, ct);
        var alcance = await visibilidad.AlcanceEjerciciosAsync(ct);
        if (ejercicio is null || !alcance.Ve(ejercicio))
        {
            return Error.NoEncontrado(CodigosError.EjercicioNoEncontrado, "No existe ese ejercicio.");
        }

        if (!SqlEjercicios.Editable(actual, ejercicio.Origen, ejercicio.CreadoPorId))
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Solo podés editar tus ejercicios.");
        }

        if (soloManuales && ejercicio.Origen == OrigenEjercicio.Catalogo)
        {
            return Error.Prohibido(CodigosError.SinPermiso, "Las imágenes de los ejercicios del catálogo no se cambian.");
        }

        return ejercicio;
    }
}
