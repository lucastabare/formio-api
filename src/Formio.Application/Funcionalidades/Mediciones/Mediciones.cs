using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Mediciones;

public sealed class MedicionDto
{
    public Guid Id { get; init; }
    public DateOnly Fecha { get; init; }
    public decimal CinturaCm { get; init; }
    public decimal CuelloCm { get; init; }
    public decimal? CaderaCm { get; init; }
    public decimal? PechoCm { get; init; }
    public decimal? BrazoCm { get; init; }
    public decimal? MusloCm { get; init; }
    public decimal? PorcentajeGrasa { get; init; }
    public string? Nota { get; init; }

    public static MedicionDto Desde(Medicion m) => new()
    {
        Id = m.Id,
        Fecha = m.Fecha,
        CinturaCm = m.CinturaCm,
        CuelloCm = m.CuelloCm,
        CaderaCm = m.CaderaCm,
        PechoCm = m.PechoCm,
        BrazoCm = m.BrazoCm,
        MusloCm = m.MusloCm,
        PorcentajeGrasa = m.PorcentajeGrasa,
        Nota = m.Nota
    };
}

public sealed record RegistrarMedicionComando(
    DateOnly? Fecha,
    decimal CinturaCm,
    decimal CuelloCm,
    decimal? CaderaCm,
    decimal? PechoCm,
    decimal? BrazoCm,
    decimal? MusloCm,
    string? Nota) : IRequest<Result<MedicionDto>>;

public sealed class RegistrarMedicionValidador : AbstractValidator<RegistrarMedicionComando>
{
    public RegistrarMedicionValidador(IReloj reloj)
    {
        RuleFor(x => x.Fecha).Must(f => f is null || f <= reloj.Hoy).WithMessage("La fecha no puede ser futura.");
        RuleFor(x => x.CinturaCm).InclusiveBetween(40m, 250m);
        RuleFor(x => x.CuelloCm).InclusiveBetween(20m, 80m);
        RuleFor(x => x.CaderaCm).InclusiveBetween(50m, 250m).When(x => x.CaderaCm is not null);
        RuleFor(x => x.PechoCm).InclusiveBetween(50m, 250m).When(x => x.PechoCm is not null);
        RuleFor(x => x.BrazoCm).InclusiveBetween(15m, 80m).When(x => x.BrazoCm is not null);
        RuleFor(x => x.MusloCm).InclusiveBetween(25m, 120m).When(x => x.MusloCm is not null);
        RuleFor(x => x.Nota).MaximumLength(500);
    }
}

public sealed class RegistrarMedicionHandler(IFormioDbContext db, IReloj reloj)
    : IRequestHandler<RegistrarMedicionComando, Result<MedicionDto>>
{
    public async Task<Result<MedicionDto>> Handle(RegistrarMedicionComando request, CancellationToken cancellationToken)
    {
        var medicion = Medicion.Registrar(new DatosMedicion(
            request.Fecha ?? reloj.Hoy, request.CinturaCm, request.CuelloCm, request.CaderaCm,
            request.PechoCm, request.BrazoCm, request.MusloCm, request.Nota));
        db.Mediciones.Add(medicion);
        await db.SaveChangesAsync(cancellationToken);
        return MedicionDto.Desde(medicion);
    }
}

public sealed record EliminarMedicionComando(Guid Id) : IRequest<Result>;

public sealed class EliminarMedicionHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<EliminarMedicionComando, Result>
{
    public async Task<Result> Handle(EliminarMedicionComando request, CancellationToken cancellationToken)
    {
        var medicion = await db.Mediciones.FirstOrDefaultAsync(m => m.Id == request.Id && m.UsuarioId == usuario.Id, cancellationToken);
        if (medicion is null)
        {
            return Error.NoEncontrado(CodigosError.MedicionNoEncontrada, "No existe esa medición.");
        }

        db.Mediciones.Remove(medicion);
        await db.SaveChangesAsync(cancellationToken);

        var perfil = await db.PerfilAsync(usuario.Id, cancellationToken);
        if (perfil is not null)
        {
            var ultima = await db.Mediciones.AsNoTracking().Where(m => m.UsuarioId == usuario.Id).OrderByDescending(m => m.Fecha)
                .Select(m => m.PorcentajeGrasa).FirstOrDefaultAsync(cancellationToken);
            perfil.AplicarPorcentajeGrasa(ultima);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Exito();
    }
}

public sealed record ListarMedicionesConsulta(DateOnly? Desde, DateOnly? Hasta) : Seguimiento.IConsultaDeSeguimiento, IRequest<Result<IReadOnlyList<MedicionDto>>>;

public sealed class ListarMedicionesHandler(ILectura lectura, IUsuarioActual usuario)
    : IRequestHandler<ListarMedicionesConsulta, Result<IReadOnlyList<MedicionDto>>>
{
    private const string Sql = """
        SELECT `Id`, `Fecha`, `CinturaCm`, `CuelloCm`, `CaderaCm`, `PechoCm`, `BrazoCm`, `MusloCm`, `PorcentajeGrasa`, `Nota`
        FROM `Mediciones`
        WHERE `UsuarioId` = @UsuarioId AND (@Desde IS NULL OR `Fecha` >= @Desde) AND (@Hasta IS NULL OR `Fecha` <= @Hasta)
        ORDER BY `Fecha` DESC
        """;

    public async Task<Result<IReadOnlyList<MedicionDto>>> Handle(ListarMedicionesConsulta request, CancellationToken cancellationToken)
    {
        var filas = await lectura.ListarAsync<MedicionDto>(Sql, new { UsuarioId = usuario.Id, request.Desde, request.Hasta }, cancellationToken);
        return Result.Exito(filas);
    }
}

public sealed class CalcularPorcentajeGrasaHandler(IFormioDbContext db)
    : INotificationHandler<MedicionRegistradaEvent>
{
    public async Task Handle(MedicionRegistradaEvent notification, CancellationToken cancellationToken)
    {
        var medicion = await db.Mediciones.FirstOrDefaultAsync(m => m.Id == notification.MedicionId, cancellationToken);
        var perfil = medicion is null ? null : await db.PerfilAsync(medicion.UsuarioId, cancellationToken);
        if (medicion is null || perfil is null)
        {
            return;
        }

        var porcentaje = perfil.Sexo is null || perfil.AlturaCm is null
            ? null
            : CalculadoraGrasaCorporal.UsNavy(perfil.Sexo.Value, perfil.AlturaCm.Value, medicion.CinturaCm, medicion.CuelloCm, medicion.CaderaCm);

        medicion.AplicarPorcentajeGrasa(porcentaje);

        var hayPosterior = await db.Mediciones.AsNoTracking()
            .AnyAsync(m => m.UsuarioId == medicion.UsuarioId && m.Id != medicion.Id && m.Fecha > medicion.Fecha, cancellationToken);
        if (!hayPosterior)
        {
            perfil.AplicarPorcentajeGrasa(porcentaje);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
