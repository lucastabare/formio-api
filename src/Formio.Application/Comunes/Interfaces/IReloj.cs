namespace Formio.Application.Comunes.Interfaces;

public interface IReloj
{
    TimeZoneInfo Zona { get; }

    DateTime UtcAhora { get; }

    DateTime Ahora { get; }

    DateOnly Hoy { get; }
}
