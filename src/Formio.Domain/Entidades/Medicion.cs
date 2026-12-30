using Formio.Domain.Comunes;
using Formio.Domain.Eventos;

namespace Formio.Domain.Entidades;

public sealed record DatosMedicion(
    DateOnly Fecha,
    decimal CinturaCm,
    decimal CuelloCm,
    decimal? CaderaCm,
    decimal? PechoCm,
    decimal? BrazoCm,
    decimal? MusloCm,
    string? Nota);

public sealed class Medicion : EntidadDeUsuario
{
    private Medicion()
    {
    }

    public DateOnly Fecha { get; private set; }

    public decimal CinturaCm { get; private set; }

    public decimal CuelloCm { get; private set; }

    public decimal? CaderaCm { get; private set; }

    public decimal? PechoCm { get; private set; }

    public decimal? BrazoCm { get; private set; }

    public decimal? MusloCm { get; private set; }

    public decimal? PorcentajeGrasa { get; private set; }

    public string? Nota { get; private set; }

    public static Medicion Registrar(DatosMedicion datos)
    {
        var medicion = new Medicion
        {
            Fecha = datos.Fecha,
            CinturaCm = datos.CinturaCm,
            CuelloCm = datos.CuelloCm,
            CaderaCm = datos.CaderaCm,
            PechoCm = datos.PechoCm,
            BrazoCm = datos.BrazoCm,
            MusloCm = datos.MusloCm,
            Nota = string.IsNullOrWhiteSpace(datos.Nota) ? null : datos.Nota.Trim()
        };
        medicion.Publicar(new MedicionRegistradaEvent(medicion.Id));
        return medicion;
    }

    public void AplicarPorcentajeGrasa(decimal? porcentaje) => PorcentajeGrasa = porcentaje;
}
