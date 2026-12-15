using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Formio.Domain.Enums;

namespace Formio.Api.Configuracion;

public sealed class ConvertidorHora : JsonConverter<TimeOnly>
{
    private static readonly string[] Formatos = ["HH:mm", "H:mm", "HH:mm:ss"];

    public override TimeOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var texto = reader.GetString();
        if (texto is not null && TimeOnly.TryParseExact(texto, Formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var hora))
        {
            return hora;
        }

        throw new JsonException("La hora tiene que tener el formato HH:mm.");
    }

    public override void Write(Utf8JsonWriter writer, TimeOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("HH:mm", CultureInfo.InvariantCulture));
}

/// <summary>
/// Días de la semana: se escriben en minúscula y sin tilde (<c>miercoles</c>, <c>sabado</c>) y se leen con o sin tilde
/// y sin importar mayúsculas (<c>miércoles</c>, <c>Sábado</c>).
/// </summary>
public sealed class ConvertidorDiaSemana : JsonConverter<DiaSemana>
{
    public override DiaSemana Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String
            && Enum.TryParse<DiaSemana>(SinTildes(reader.GetString() ?? string.Empty), ignoreCase: true, out var dia)
            && Enum.IsDefined(dia)
            && !int.TryParse(reader.GetString(), out _))
        {
            return dia;
        }

        throw new JsonException("Día inválido: lunes, martes, miercoles, jueves, viernes, sabado o domingo.");
    }

    public override void Write(Utf8JsonWriter writer, DiaSemana value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString().ToLowerInvariant());

    private static string SinTildes(string texto)
    {
        var descompuesto = texto.Trim().Normalize(NormalizationForm.FormD);
        var limpio = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                limpio.Append(c);
            }
        }

        return limpio.ToString().Normalize(NormalizationForm.FormC);
    }
}

public static class ConfiguracionJson
{
    public static void Aplicar(JsonSerializerOptions opciones)
    {
        opciones.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        opciones.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        opciones.Converters.Add(new ConvertidorDiaSemana());
        opciones.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        opciones.Converters.Add(new ConvertidorHora());
    }
}
