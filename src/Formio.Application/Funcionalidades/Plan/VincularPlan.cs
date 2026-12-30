using Formio.Domain.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Gimnasio;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Formio.Application.Funcionalidades.Plan;

/// <summary>Resultado del re-vínculo.</summary>
/// <param name="Puestos">Ejercicios de todos los planes (activo y anteriores) revisados.</param>
/// <param name="Vinculados">Estaban sin ejercicio del catálogo y ahora tienen uno.</param>
/// <param name="Corregidos">Apuntaban a otro ejercicio (p. ej. por la búsqueda por nombre que había antes) y se corrigieron.</param>
/// <param name="YaVinculados">Ya apuntaban al ejercicio de la tabla: no se tocaron.</param>
/// <param name="SeriesActualizadas">Series ya registradas de esos puestos que pasan a contar en el historial del ejercicio.</param>
/// <param name="SinCatalogo">Claves con equivalencia cuyo ejercicio todavía no está importado (correr la importación).</param>
/// <param name="SinEquivalencia">Claves que no están en la tabla de equivalencias (quedan como estaban).</param>
public sealed record VinculoPlanDto(
    int Puestos, int Vinculados, int Corregidos, int YaVinculados, int SeriesActualizadas,
    IReadOnlyList<string> SinCatalogo, IReadOnlyList<string> SinEquivalencia);

/// <summary>
/// Vincula los ejercicios de los planes ya generados con el catálogo importado según
/// <see cref="EquivalenciasCatalogoPlan"/>. Idempotente: una segunda corrida no cambia nada. No borra sesiones ni
/// series: solo completa <c>RutinaEjercicios.EjercicioId</c> y el <c>EjercicioId</c> de las series de esos puestos.
/// </summary>
public sealed record VincularPlanConCatalogoComando : IRequest<Result<VinculoPlanDto>>;

public sealed class VincularPlanConCatalogoHandler(IFormioDbContext db, ILogger<VincularPlanConCatalogoHandler> logger)
    : IRequestHandler<VincularPlanConCatalogoComando, Result<VinculoPlanDto>>
{
    public async Task<Result<VinculoPlanDto>> Handle(VincularPlanConCatalogoComando request, CancellationToken cancellationToken)
    {
        var catalogo = await CatalogoPlan.IdsAsync(db, cancellationToken);
        // Solo los planes generados: los asignados ya apuntan al ejercicio elegido por el profe.
        var generados = db.RutinasPlan
            .Join(db.PlanesEntrenamiento.Where(p => p.Origen == Domain.Enums.OrigenPlan.Generado), r => r.PlanId, p => p.Id, (r, p) => r.Id);
        var puestos = await db.RutinaEjercicios.Where(e => generados.Contains(e.RutinaId)).ToListAsync(cancellationToken);

        int vinculados = 0, corregidos = 0, yaVinculados = 0;
        var sinCatalogo = new SortedSet<string>(StringComparer.Ordinal);
        var sinEquivalencia = new SortedSet<string>(StringComparer.Ordinal);
        var destino = new Dictionary<Guid, Guid>();

        foreach (var puesto in puestos)
        {
            var equivalencia = EquivalenciasCatalogoPlan.De(puesto.Clave);
            if (equivalencia?.IdExterno is null)
            {
                // Sin equivalente: si alguna vez se vinculó se respeta, no se borra.
                if (equivalencia is null)
                {
                    sinEquivalencia.Add(puesto.Clave);
                }

                continue;
            }

            if (!catalogo.TryGetValue(equivalencia.IdExterno, out var ejercicioId))
            {
                sinCatalogo.Add(puesto.Clave);
                continue;
            }

            var anterior = puesto.EjercicioId;
            if (puesto.VincularEjercicio(ejercicioId))
            {
                if (anterior is null)
                {
                    vinculados++;
                }
                else
                {
                    corregidos++;
                }
            }
            else
            {
                yaVinculados++;
            }

            destino[puesto.Id] = ejercicioId;
        }

        // Las series guardan una copia del ejercicio del puesto al registrarse: las de puestos que estaban sin vincular
        // (o mal vinculados) no aparecían en el historial por ejercicio.
        var puestosIds = destino.Keys.ToList();
        var series = await db.SeriesEntrenamiento
            .Where(s => puestosIds.Contains(s.RutinaEjercicioId))
            .ToListAsync(cancellationToken);
        var seriesActualizadas = series.Count(s => s.VincularEjercicio(destino[s.RutinaEjercicioId]));

        await db.SaveChangesAsync(cancellationToken);

        var resultado = new VinculoPlanDto(
            puestos.Count, vinculados, corregidos, yaVinculados, seriesActualizadas, sinCatalogo.ToList(), sinEquivalencia.ToList());
        logger.LogInformation("Plan vinculado con el catálogo: {@Vinculo}", resultado);
        return resultado;
    }
}
