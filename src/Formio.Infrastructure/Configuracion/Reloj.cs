using Formio.Application.Comunes.Interfaces;

namespace Formio.Infrastructure.Configuracion;

public sealed class Reloj(TimeProvider tiempo) : IReloj
{
    public const string ZonaHoraria = "America/Argentina/Cordoba";

    public TimeZoneInfo Zona { get; } = ResolverZona();

    public DateTime UtcAhora => tiempo.GetUtcNow().UtcDateTime;

    public DateTime Ahora => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(UtcAhora, Zona), DateTimeKind.Unspecified);

    public DateOnly Hoy => DateOnly.FromDateTime(Ahora);

    public static TimeZoneInfo ResolverZona()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(ZonaHoraria);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Argentina Standard Time");
        }
    }
}
