using Formio.Domain.Entidades;
using Formio.Domain.Enums;

namespace Formio.Domain.Gimnasio;

/// <summary>
/// El generador automático (<see cref="PlantillaPlanPrincipiante"/> + <see cref="ProgresionPlan"/>) pasado a 12 semanas
/// explícitas: A (lunes), B (miércoles) y C (viernes), donde C repite A en las semanas impares y B en las pares (la
/// alternancia A/B del generador con 3 días). Desde la semana 5 suma D, cardio (sábado).
/// </summary>
public static class PlantillaInicialBajoImpacto
{
    public const string Nombre = "Inicial bajo impacto";
    public const int Semanas = 12;

    public static readonly DatosPlantilla Datos = new(Nombre, PlantillaPlanPrincipiante.Descripcion, ObjetivoPlantilla.BajarDePeso,
        NivelPlantilla.Principiante);

    /// <summary>Árbol de las 12 semanas. Null si falta en el catálogo algún ejercicio de la tabla de equivalencias.</summary>
    public static IReadOnlyList<SemanaArbol>? Construir(Func<string, Guid?> ejercicioPorClave)
    {
        var semanas = new List<SemanaArbol>();
        for (var semana = 1; semana <= Semanas; semana++)
        {
            var a = PlantillaPlanPrincipiante.Rutina(PlantillaPlanPrincipiante.CodigoA);
            var b = PlantillaPlanPrincipiante.Rutina(PlantillaPlanPrincipiante.CodigoB);
            var c = semana % 2 == 1 ? a : b;
            var rutinas = new List<RutinaArbol?>
            {
                Rutina("A", a, DiaSemana.Lunes, semana, ejercicioPorClave),
                Rutina("B", b, DiaSemana.Miercoles, semana, ejercicioPorClave),
                Rutina("C", c, DiaSemana.Viernes, semana, ejercicioPorClave)
            };
            if (semana >= PlantillaPlanPrincipiante.SemanaInicioCardio)
            {
                rutinas.Add(Rutina("D", PlantillaPlanPrincipiante.Rutina(PlantillaPlanPrincipiante.CodigoCardio), DiaSemana.Sabado, semana,
                    ejercicioPorClave));
            }

            if (rutinas.Any(r => r is null))
            {
                return null;
            }

            semanas.Add(new SemanaArbol(rutinas.Select(r => r!).ToList()));
        }

        return semanas;
    }

    private static RutinaArbol? Rutina(string letra, RutinaPlantilla origen, DiaSemana dia, int semana, Func<string, Guid?> ejercicioPorClave)
    {
        var ejercicios = new List<EjercicioArbol>();
        foreach (var puesto in origen.Puestos)
        {
            if (ejercicioPorClave(puesto.Clave) is not { } ejercicioId)
            {
                return null;
            }

            var p = ProgresionPlan.Prescribir(puesto.Tipo, semana, puesto.DuracionMinBase, puesto.EsCalentamiento);
            var indicacion = puesto.Notas is null ? p.Indicacion : $"{puesto.Notas} {p.Indicacion}";
            ejercicios.Add(new EjercicioArbol(null, ejercicioId, p.Series, p.RepsMin, p.RepsMax, p.DuracionMin, p.DuracionSeg, p.DescansoSeg,
                indicacion.Length <= ArbolPlan.MaxIndicacion ? indicacion : indicacion[..ArbolPlan.MaxIndicacion]));
        }

        return new RutinaArbol(null, letra, origen.Nombre, dia, ejercicios);
    }
}
