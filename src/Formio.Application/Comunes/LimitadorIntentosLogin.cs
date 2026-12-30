using System.Collections.Concurrent;
using Formio.Application.Comunes.Interfaces;

namespace Formio.Application.Comunes;

/// <summary>
/// Intentos fallidos de login por email (además del límite por IP de ASP.NET): 5 cada 15 minutos. En memoria del
/// proceso (singleton); un login exitoso reinicia el contador.
/// </summary>
public sealed class LimitadorIntentosLogin(IReloj reloj)
{
    public const int MaximoFallos = 5;
    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Intentos> _porEmail = new(StringComparer.Ordinal);

    public bool EstaBloqueado(string email) =>
        _porEmail.TryGetValue(email, out var intentos) && intentos.Vigentes(reloj.UtcAhora) >= MaximoFallos;

    public void RegistrarFallo(string email)
    {
        var ahora = reloj.UtcAhora;
        _porEmail.AddOrUpdate(email, _ => new Intentos(ahora), (_, actual) => actual.Sumar(ahora));
        if (_porEmail.Count > 10_000)
        {
            foreach (var vencido in _porEmail.Where(p => p.Value.Vigentes(ahora) == 0).Select(p => p.Key).ToList())
            {
                _porEmail.TryRemove(vencido, out _);
            }
        }
    }

    public void Reiniciar(string email) => _porEmail.TryRemove(email, out _);

    private sealed record Intentos(DateTime Inicio, int Cantidad = 1)
    {
        public int Vigentes(DateTime ahora) => ahora - Inicio > Ventana ? 0 : Cantidad;

        public Intentos Sumar(DateTime ahora) => ahora - Inicio > Ventana ? new Intentos(ahora) : this with { Cantidad = Cantidad + 1 };
    }
}
