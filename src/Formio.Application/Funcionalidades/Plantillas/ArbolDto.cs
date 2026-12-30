using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Enums;
using Formio.Domain.Gimnasio;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Plantillas;

public sealed record EjercicioArbolDto(
    Guid Id,
    Guid EjercicioId,
    string Nombre,
    string? GrupoMuscular,
    string? Miniatura,
    IReadOnlyList<string> Imagenes,
    int Series,
    int? RepsMin,
    int? RepsMax,
    int? DuracionMin,
    int? DuracionSeg,
    int DescansoSeg,
    string? Indicacion);

public sealed record RutinaArbolDto(Guid Id, string Letra, string Nombre, DiaSemana? DiaSugerido, IReadOnlyList<EjercicioArbolDto> Ejercicios);

public sealed record SemanaArbolDto(int Numero, IReadOnlyList<RutinaArbolDto> Rutinas);

/// <summary>Árbol de semanas con los datos de cada ejercicio (nombre en español, grupo e imágenes). Lo usan plantillas y planes.</summary>
public sealed class MapeadorArbol(IFormioDbContext db, IAlmacenObjetos almacen)
{
    public async Task<IReadOnlyList<SemanaArbolDto>> MapearAsync(IReadOnlyList<SemanaArbol> semanas, CancellationToken ct)
    {
        var ids = semanas.SelectMany(s => s.Rutinas).SelectMany(r => r.Ejercicios).Select(e => e.EjercicioId).Distinct().ToList();
        var info = await db.Ejercicios.AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, Nombre = e.NombreEs ?? e.Nombre, Grupo = e.GrupoMuscularEs ?? e.GrupoMuscular, e.Imagen1Key, e.Imagen2Key })
            .ToDictionaryAsync(e => e.Id, ct);

        return semanas.Select((s, i) => new SemanaArbolDto(i + 1, s.Rutinas.Select(r => new RutinaArbolDto(
            r.Id ?? Guid.Empty,
            r.Letra,
            r.Nombre,
            r.DiaSugerido,
            r.Ejercicios.Select(e =>
            {
                var datos = info.GetValueOrDefault(e.EjercicioId);
                var imagenes = datos is null
                    ? []
                    : new[] { almacen.UrlPublica(datos.Imagen1Key), almacen.UrlPublica(datos.Imagen2Key) }.OfType<string>().ToList();
                return new EjercicioArbolDto(
                    e.Id ?? Guid.Empty, e.EjercicioId, datos?.Nombre ?? "Ejercicio", datos?.Grupo, imagenes.FirstOrDefault(), imagenes,
                    e.Series, e.RepsMin, e.RepsMax, e.DuracionMin, e.DuracionSeg, e.DescansoSeg, e.Indicacion);
            }).ToList())).ToList())).ToList();
    }
}
