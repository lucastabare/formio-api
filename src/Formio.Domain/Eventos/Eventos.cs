using Formio.Domain.Comunes;

namespace Formio.Domain.Eventos;

public sealed record PesoRegistradoEvent(Guid PesajeId, DateOnly Fecha, decimal PesoKg) : IEventoDominio;

public sealed record PesoEliminadoEvent(DateOnly Fecha) : IEventoDominio;

public sealed record PesoModificadoEvent(Guid PesajeId, DateOnly FechaAnterior, DateOnly Fecha, decimal PesoKg) : IEventoDominio;

public sealed record ComidaRegistradaEvent(Guid ComidaId, DateOnly Fecha) : IEventoDominio;

public sealed record ComidaModificadaEvent(DateOnly Fecha) : IEventoDominio;

public sealed record EntrenamientoCompletadoEvent(Guid SesionId, DateOnly Fecha) : IEventoDominio;

public sealed record CintaRegistradaEvent(Guid SesionCintaId, DateOnly Fecha, decimal KcalEstimadas) : IEventoDominio;

public sealed record MedicionRegistradaEvent(Guid MedicionId) : IEventoDominio;

public sealed record PerfilActualizadoEvent(Guid PerfilId) : IEventoDominio;

public sealed record LogroObtenidoEvent(Guid LogroId) : IEventoDominio;
