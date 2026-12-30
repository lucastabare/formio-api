using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using MediatR;

namespace Formio.Application.Funcionalidades.Perfil;

public sealed record ActualizarPerfilComando(
    int Edad,
    Sexo Sexo,
    decimal AlturaCm,
    NivelActividad NivelActividad,
    decimal? PesoObjetivoKg,
    decimal RitmoObjetivoKgSemana,
    IReadOnlyList<DiaSemana> DiasGym,
    TimeOnly HoraGym,
    DiaSemana? DiaCardio,
    TimeOnly HoraLimitePeso,
    TimeOnly? HoraDaily = null,
    IReadOnlyList<DiaSemana>? DiasDaily = null,
    bool? TieneCinta = null) : IRequest<Result<PerfilDto>>;

public sealed class ActualizarPerfilValidador : AbstractValidator<ActualizarPerfilComando>
{
    public ActualizarPerfilValidador()
    {
        RuleFor(x => x.Edad).InclusiveBetween(14, 100);
        RuleFor(x => x.Sexo).IsInEnum();
        RuleFor(x => x.AlturaCm).InclusiveBetween(120m, 230m);
        RuleFor(x => x.NivelActividad).IsInEnum();
        RuleFor(x => x.PesoObjetivoKg).InclusiveBetween(35m, 250m).When(x => x.PesoObjetivoKg is not null);
        RuleFor(x => x.RitmoObjetivoKgSemana).InclusiveBetween(0.1m, 1m);
        RuleFor(x => x.DiasGym).NotNull().Must(d => d.Count is >= 1 and <= 6)
            .WithMessage("Elegí entre 1 y 6 días de gym.");
        RuleForEach(x => x.DiasGym).IsInEnum();
        RuleFor(x => x.DiaCardio).IsInEnum().When(x => x.DiaCardio is not null);
        RuleFor(x => x.DiaCardio)
            .Must((x, dia) => dia is null || x.DiasGym is null || !x.DiasGym.Contains(dia.Value))
            .WithMessage("El día de cardio no puede ser un día de gym.");
        RuleForEach(x => x.DiasDaily).IsInEnum();
        RuleFor(x => x.DiasDaily)
            .Must(d => d!.Distinct().Count() == d!.Count)
            .When(x => x.DiasDaily is not null)
            .WithMessage("Hay días de daily repetidos.");
    }
}

public sealed class ActualizarPerfilHandler(IFormioDbContext db, ISender mediador, IUsuarioActual usuario)
    : IRequestHandler<ActualizarPerfilComando, Result<PerfilDto>>
{
    public async Task<Result<PerfilDto>> Handle(ActualizarPerfilComando request, CancellationToken cancellationToken)
    {
        var perfil = await db.PerfilAsync(usuario.Id, cancellationToken);
        if (perfil is null)
        {
            return Error.NoEncontrado(CodigosError.PerfilNoEncontrado, "Todavía no hay perfil.");
        }

        perfil.Actualizar(new DatosPerfil(
            request.Edad,
            request.Sexo,
            request.AlturaCm,
            request.NivelActividad,
            request.PesoObjetivoKg,
            request.RitmoObjetivoKgSemana,
            request.DiasGym.Select(d => d.ADayOfWeek()).ToList(),
            request.HoraGym,
            request.DiaCardio?.ADayOfWeek(),
            request.HoraLimitePeso,
            request.HoraDaily,
            request.DiasDaily?.Select(d => d.ADayOfWeek()).ToList(),
            request.TieneCinta));

        await db.SaveChangesAsync(cancellationToken);
        return await mediador.Send(new ObtenerPerfilConsulta(), cancellationToken);
    }
}
