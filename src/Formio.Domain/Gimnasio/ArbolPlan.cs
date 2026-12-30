using Formio.Domain.Enums;

namespace Formio.Domain.Gimnasio;

/// <summary>Un ejercicio dentro de una rutina de plantilla o de plan: reps (mín/máx), minutos o segundos.</summary>
public sealed record EjercicioArbol(
    Guid? Id,
    Guid EjercicioId,
    int Series,
    int? RepsMin,
    int? RepsMax,
    int? DuracionMin,
    int? DuracionSeg,
    int DescansoSeg,
    string? Indicacion)
{
    /// <summary>Tipo para la sesión y el peso sugerido: reps → fuerza, segundos → core, minutos → cardio.</summary>
    public TipoEjercicioPlan Tipo => DuracionMin is not null ? TipoEjercicioPlan.Cardio
        : DuracionSeg is not null ? TipoEjercicioPlan.Core
        : TipoEjercicioPlan.Fuerza;
}

public sealed record RutinaArbol(Guid? Id, string Letra, string Nombre, DiaSemana? DiaSugerido, IReadOnlyList<EjercicioArbol> Ejercicios);

public sealed record SemanaArbol(IReadOnlyList<RutinaArbol> Rutinas);

public sealed record ErrorArbol(string Campo, string Mensaje);

/// <summary>
/// Árbol de una plantilla o de un plan (semanas → rutinas → ejercicios). El orden de las listas es el orden: semanas
/// numeradas 1..N, rutinas y ejercicios por posición. Reglas y operaciones (duplicar) compartidas por la API y la web.
/// </summary>
public static class ArbolPlan
{
    public const int MaxSemanas = 52;
    public const int MaxRutinasPorSemana = 7;
    public const int MaxEjerciciosPorRutina = 30;
    public const int MaxIndicacion = 200;
    public const int MaxNombreRutina = 80;

    public static IReadOnlyList<ErrorArbol> Validar(IReadOnlyList<SemanaArbol>? semanas)
    {
        var errores = new List<ErrorArbol>();
        if (semanas is null || semanas.Count == 0)
        {
            errores.Add(new("semanas", "Agregá al menos una semana."));
            return errores;
        }

        if (semanas.Count > MaxSemanas)
        {
            errores.Add(new("semanas", $"Hasta {MaxSemanas} semanas."));
        }

        for (var s = 0; s < semanas.Count; s++)
        {
            var semana = semanas[s];
            var campoSemana = $"semanas[{s}]";
            if (semana.Rutinas is null || semana.Rutinas.Count == 0)
            {
                errores.Add(new($"{campoSemana}.rutinas", $"La semana {s + 1} necesita al menos una rutina."));
                continue;
            }

            if (semana.Rutinas.Count > MaxRutinasPorSemana)
            {
                errores.Add(new($"{campoSemana}.rutinas", $"Hasta {MaxRutinasPorSemana} rutinas por semana."));
            }

            var letras = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var r = 0; r < semana.Rutinas.Count; r++)
            {
                var rutina = semana.Rutinas[r];
                var campoRutina = $"{campoSemana}.rutinas[{r}]";
                var letra = rutina.Letra?.Trim() ?? string.Empty;
                if (letra.Length is < 1 or > 2 || !letra.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'))
                {
                    errores.Add(new($"{campoRutina}.letra", "La letra va de la A a la Z (hasta 2 letras)."));
                }
                else if (!letras.Add(letra))
                {
                    errores.Add(new($"{campoRutina}.letra", $"La letra {letra.ToUpperInvariant()} ya está en la semana {s + 1}."));
                }

                if (string.IsNullOrWhiteSpace(rutina.Nombre) || rutina.Nombre.Trim().Length > MaxNombreRutina)
                {
                    errores.Add(new($"{campoRutina}.nombre", $"El nombre de la rutina va de 1 a {MaxNombreRutina} caracteres."));
                }

                if (rutina.DiaSugerido is { } dia && !Enum.IsDefined(dia))
                {
                    errores.Add(new($"{campoRutina}.diaSugerido", "Día inválido."));
                }

                if (rutina.Ejercicios is null || rutina.Ejercicios.Count == 0)
                {
                    errores.Add(new($"{campoRutina}.ejercicios", "La rutina necesita al menos un ejercicio."));
                    continue;
                }

                if (rutina.Ejercicios.Count > MaxEjerciciosPorRutina)
                {
                    errores.Add(new($"{campoRutina}.ejercicios", $"Hasta {MaxEjerciciosPorRutina} ejercicios por rutina."));
                }

                for (var e = 0; e < rutina.Ejercicios.Count; e++)
                {
                    ValidarEjercicio(rutina.Ejercicios[e], $"{campoRutina}.ejercicios[{e}]", errores);
                }
            }
        }

        return errores;
    }

    private static void ValidarEjercicio(EjercicioArbol ej, string campo, List<ErrorArbol> errores)
    {
        if (ej.EjercicioId == Guid.Empty)
        {
            errores.Add(new($"{campo}.ejercicioId", "Elegí el ejercicio."));
        }

        if (ej.Series is < 1 or > 10)
        {
            errores.Add(new($"{campo}.series", "Las series van de 1 a 10."));
        }

        var conReps = ej.RepsMin is not null || ej.RepsMax is not null;
        var formas = (conReps ? 1 : 0) + (ej.DuracionMin is not null ? 1 : 0) + (ej.DuracionSeg is not null ? 1 : 0);
        if (formas != 1)
        {
            errores.Add(new($"{campo}.repsMin", "Indicá reps, minutos o segundos (una sola forma)."));
        }

        if (conReps)
        {
            if (ej.RepsMin is not { } min || ej.RepsMax is not { } max)
            {
                errores.Add(new($"{campo}.repsMax", "Completá las reps mínimas y máximas."));
            }
            else
            {
                if (min is < 1 or > 100)
                {
                    errores.Add(new($"{campo}.repsMin", "Las reps van de 1 a 100."));
                }

                if (max is < 1 or > 100)
                {
                    errores.Add(new($"{campo}.repsMax", "Las reps van de 1 a 100."));
                }
                else if (min > max)
                {
                    errores.Add(new($"{campo}.repsMax", "Las reps máximas no pueden ser menos que las mínimas."));
                }
            }
        }

        if (ej.DuracionMin is { } minutos && minutos is < 1 or > 180)
        {
            errores.Add(new($"{campo}.duracionMin", "La duración va de 1 a 180 minutos."));
        }

        if (ej.DuracionSeg is { } segundos && segundos is < 1 or > 600)
        {
            errores.Add(new($"{campo}.duracionSeg", "La duración va de 1 a 600 segundos."));
        }

        if (ej.DescansoSeg is < 0 or > 600)
        {
            errores.Add(new($"{campo}.descansoSeg", "El descanso va de 0 a 600 segundos."));
        }

        if (ej.Indicacion is { Length: > MaxIndicacion })
        {
            errores.Add(new($"{campo}.indicacion", $"La indicación puede tener hasta {MaxIndicacion} caracteres."));
        }
    }

    /// <summary>Copia la semana <paramref name="numero"/> (1..N) al final o después de <paramref name="despuesDe"/>. Sin ids.</summary>
    public static IReadOnlyList<SemanaArbol> DuplicarSemana(IReadOnlyList<SemanaArbol> semanas, int numero, int? despuesDe = null)
    {
        if (numero < 1 || numero > semanas.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(numero), "No existe esa semana.");
        }

        var posicion = despuesDe is { } d ? Math.Clamp(d, 0, semanas.Count) : semanas.Count;
        var lista = semanas.ToList();
        lista.Insert(posicion, SinIds(semanas[numero - 1]));
        return lista;
    }

    /// <summary>Copia la rutina en la misma semana, a continuación, con la siguiente letra libre. Sin ids.</summary>
    public static IReadOnlyList<SemanaArbol> DuplicarRutina(IReadOnlyList<SemanaArbol> semanas, int numeroSemana, int indiceRutina)
    {
        var semana = semanas[numeroSemana - 1];
        var original = semana.Rutinas[indiceRutina];
        var copia = SinIds(original) with { Letra = SiguienteLetra(semana.Rutinas.Select(r => r.Letra)) };
        var rutinas = semana.Rutinas.ToList();
        rutinas.Insert(indiceRutina + 1, copia);
        var lista = semanas.ToList();
        lista[numeroSemana - 1] = new SemanaArbol(rutinas);
        return lista;
    }

    /// <summary>La primera letra A–Z (o AA, AB…) que no está usada.</summary>
    public static string SiguienteLetra(IEnumerable<string> usadas)
    {
        var ocupadas = new HashSet<string>(usadas.Select(u => u.Trim().ToUpperInvariant()));
        foreach (var candidata in Letras())
        {
            if (!ocupadas.Contains(candidata))
            {
                return candidata;
            }
        }

        throw new InvalidOperationException("No quedan letras.");
    }

    private static IEnumerable<string> Letras()
    {
        for (var c = 'A'; c <= 'Z'; c++)
        {
            yield return c.ToString();
        }

        for (var a = 'A'; a <= 'Z'; a++)
        {
            for (var b = 'A'; b <= 'Z'; b++)
            {
                yield return $"{a}{b}";
            }
        }
    }

    public static SemanaArbol SinIds(SemanaArbol semana) => new(semana.Rutinas.Select(SinIds).ToList());

    public static RutinaArbol SinIds(RutinaArbol rutina) =>
        rutina with { Id = null, Ejercicios = rutina.Ejercicios.Select(e => e with { Id = null }).ToList() };
}
