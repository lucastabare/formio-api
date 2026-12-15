namespace Formio.Domain.Comunes;

public abstract class Entidad
{
    private readonly List<IEventoDominio> _eventos = [];

    public Guid Id { get; protected set; } = Guid.NewGuid();

    public IReadOnlyCollection<IEventoDominio> Eventos => _eventos;

    protected void Publicar(IEventoDominio evento) => _eventos.Add(evento);

    public void LimpiarEventos() => _eventos.Clear();
}
