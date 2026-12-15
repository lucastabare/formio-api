namespace Formio.Application.Comunes;

public sealed record Paginado<T>(IReadOnlyList<T> Items, int Total, int Pagina, int Tamanio);
