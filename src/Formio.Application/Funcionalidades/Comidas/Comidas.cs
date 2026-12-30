using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Domain.Eventos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Comidas;

public sealed record ItemInput(
    Guid? AlimentoId,
    string Descripcion,
    decimal Gramos,
    decimal? Kcal,
    decimal? ProteinaG,
    decimal? CarbohidratosG,
    decimal? GrasaG,
    OrigenItem? Origen = null);

public sealed record ItemDto(Guid Id, Guid? AlimentoId, string Descripcion, decimal Gramos, decimal Kcal, decimal ProteinaG, decimal CarbohidratosG, decimal GrasaG, OrigenItem Origen);

public sealed record ComidaDto(
    Guid Id, DateOnly Fecha, TipoComida Tipo, TimeOnly? Hora, string? Nota,
    decimal KcalTotal, decimal ProteinaG, decimal CarbohidratosG, decimal GrasaG, IReadOnlyList<ItemDto> Items);

public sealed class ItemInputValidador : AbstractValidator<ItemInput>
{
    public ItemInputValidador()
    {
        RuleFor(x => x.Descripcion).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Gramos).InclusiveBetween(1m, 3000m);
        RuleFor(x => x.Kcal).InclusiveBetween(0m, 10000m).When(x => x.Kcal is not null);
        RuleFor(x => x.ProteinaG).InclusiveBetween(0m, 1000m).When(x => x.ProteinaG is not null);
        RuleFor(x => x.CarbohidratosG).InclusiveBetween(0m, 1000m).When(x => x.CarbohidratosG is not null);
        RuleFor(x => x.GrasaG).InclusiveBetween(0m, 1000m).When(x => x.GrasaG is not null);
        RuleFor(x => x.Origen).IsInEnum().When(x => x.Origen is not null);
        RuleFor(x => x).Must(x => x.AlimentoId is not null || x.Kcal is not null)
            .WithName("kcal").WithMessage("Indicá un alimento del catálogo o las kcal.");
    }
}

internal static class ItemsComida
{
    public static async Task<Result<IReadOnlyList<DatosItem>>> ResolverAsync(IFormioDbContext db, IReadOnlyList<ItemInput> items, CancellationToken ct)
    {
        var ids = items.Where(i => i.AlimentoId is not null).Select(i => i.AlimentoId!.Value).Distinct().ToList();
        var alimentos = await db.Alimentos.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);

        var datos = new List<DatosItem>();
        foreach (var item in items)
        {
            Alimento? alimento = null;
            if (item.AlimentoId is { } id && !alimentos.TryGetValue(id, out alimento))
            {
                return Error.NoEncontrado(CodigosError.AlimentoNoEncontrado, $"No existe el alimento {id}.");
            }

            var nutrientes = item.Kcal is null && alimento is not null
                ? alimento.Para(item.Gramos)
                : new Nutrientes(item.Kcal ?? 0, item.ProteinaG ?? 0, item.CarbohidratosG ?? 0, item.GrasaG ?? 0);

            var origen = item.Origen ?? (alimento is not null ? OrigenItem.Catalogo : OrigenItem.Manual);
            datos.Add(new DatosItem(item.AlimentoId, item.Descripcion, item.Gramos, nutrientes, origen));
        }

        return datos;
    }

    public static ComidaDto ADto(Comida c) => new(
        c.Id, c.Fecha, c.Tipo, c.Hora, c.Nota, c.KcalTotal, c.ProteinaG, c.CarbohidratosG, c.GrasaG,
        c.Items.Select(i => new ItemDto(i.Id, i.AlimentoId, i.Descripcion, i.Gramos, i.Kcal, i.ProteinaG, i.CarbohidratosG, i.GrasaG, i.Origen)).ToList());

    public static Task<Comida?> CargarAsync(IFormioDbContext db, Guid usuarioId, Guid id, CancellationToken ct) =>
        db.Comidas.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id && c.UsuarioId == usuarioId, ct);
}

public sealed record CrearComidaComando(DateOnly? Fecha, TipoComida Tipo, TimeOnly? Hora, string? Nota, IReadOnlyList<ItemInput> Items)
    : IRequest<Result<ComidaDto>>;

public sealed class CrearComidaValidador : AbstractValidator<CrearComidaComando>
{
    public CrearComidaValidador(IReloj reloj)
    {
        RuleFor(x => x.Fecha).Must(f => f is null || f <= reloj.Hoy).WithMessage("La fecha no puede ser futura.");
        RuleFor(x => x.Tipo).IsInEnum();
        RuleFor(x => x.Nota).MaximumLength(500);
        RuleFor(x => x.Items).NotNull().Must(i => i.Count is >= 1 and <= 50).WithMessage("Entre 1 y 50 ítems.");
        RuleForEach(x => x.Items).SetValidator(new ItemInputValidador());
    }
}

public sealed class CrearComidaHandler(IFormioDbContext db, IReloj reloj) : IRequestHandler<CrearComidaComando, Result<ComidaDto>>
{
    public async Task<Result<ComidaDto>> Handle(CrearComidaComando request, CancellationToken cancellationToken)
    {
        var items = await ItemsComida.ResolverAsync(db, request.Items, cancellationToken);
        if (items.EsFallido)
        {
            return items.Error;
        }

        var comida = Comida.Crear(request.Fecha ?? reloj.Hoy, request.Tipo, request.Hora, request.Nota, items.Value);
        db.Comidas.Add(comida);
        await db.SaveChangesAsync(cancellationToken);
        return ItemsComida.ADto(comida);
    }
}

public sealed record AgregarItemComando(Guid ComidaId, ItemInput Item) : IRequest<Result<ComidaDto>>;

public sealed class AgregarItemValidador : AbstractValidator<AgregarItemComando>
{
    public AgregarItemValidador() => RuleFor(x => x.Item).NotNull().SetValidator(new ItemInputValidador());
}

public sealed class AgregarItemHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<AgregarItemComando, Result<ComidaDto>>
{
    public async Task<Result<ComidaDto>> Handle(AgregarItemComando request, CancellationToken cancellationToken)
    {
        var comida = await ItemsComida.CargarAsync(db, usuario.Id, request.ComidaId, cancellationToken);
        if (comida is null)
        {
            return Error.NoEncontrado(CodigosError.ComidaNoEncontrada, "No existe esa comida.");
        }

        var items = await ItemsComida.ResolverAsync(db, [request.Item], cancellationToken);
        if (items.EsFallido)
        {
            return items.Error;
        }

        db.ComidaItems.Add(comida.AgregarItem(items.Value[0]));
        await db.SaveChangesAsync(cancellationToken);
        return ItemsComida.ADto(comida);
    }
}

public sealed record QuitarItemComando(Guid ComidaId, Guid ItemId) : IRequest<Result<ComidaDto>>;

public sealed class QuitarItemHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<QuitarItemComando, Result<ComidaDto>>
{
    public async Task<Result<ComidaDto>> Handle(QuitarItemComando request, CancellationToken cancellationToken)
    {
        var comida = await ItemsComida.CargarAsync(db, usuario.Id, request.ComidaId, cancellationToken);
        if (comida is null)
        {
            return Error.NoEncontrado(CodigosError.ComidaNoEncontrada, "No existe esa comida.");
        }

        var item = comida.Items.FirstOrDefault(i => i.Id == request.ItemId);
        if (item is null || !comida.QuitarItem(item.Id))
        {
            return Error.NoEncontrado(CodigosError.ItemNoEncontrado, "Ese ítem no es de esta comida.");
        }

        db.ComidaItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        return ItemsComida.ADto(comida);
    }
}

public sealed record EliminarComidaComando(Guid Id) : IRequest<Result>;

public sealed class EliminarComidaHandler(IFormioDbContext db, IUsuarioActual usuario) : IRequestHandler<EliminarComidaComando, Result>
{
    public async Task<Result> Handle(EliminarComidaComando request, CancellationToken cancellationToken)
    {
        var comida = await ItemsComida.CargarAsync(db, usuario.Id, request.Id, cancellationToken);
        if (comida is null)
        {
            return Error.NoEncontrado(CodigosError.ComidaNoEncontrada, "No existe esa comida.");
        }

        comida.Eliminar();
        db.ComidaItems.RemoveRange(comida.Items);
        db.Comidas.Remove(comida);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Exito();
    }
}

public sealed class RecalcularResumenDiarioHandler(IFormioDbContext db, IReloj reloj, IUsuarioActual usuario)
    : INotificationHandler<ComidaRegistradaEvent>, INotificationHandler<ComidaModificadaEvent>
{
    public Task Handle(ComidaRegistradaEvent notification, CancellationToken cancellationToken) => RecalcularAsync(notification.Fecha, cancellationToken);

    public Task Handle(ComidaModificadaEvent notification, CancellationToken cancellationToken) => RecalcularAsync(notification.Fecha, cancellationToken);

    private async Task RecalcularAsync(DateOnly fecha, CancellationToken ct)
    {
        var comidas = await db.Comidas.AsNoTracking()
            .Where(c => c.UsuarioId == usuario.Id && c.Fecha == fecha)
            .Select(c => new { c.KcalTotal, c.ProteinaG, c.CarbohidratosG, c.GrasaG })
            .ToListAsync(ct);

        var total = comidas.Aggregate(Nutrientes.Cero, (a, c) => a + new Nutrientes(c.KcalTotal, c.ProteinaG, c.CarbohidratosG, c.GrasaG));
        var perfil = await db.PerfilAsync(usuario.Id, ct);

        var resumen = await db.ResumenesDiarios.FirstOrDefaultAsync(r => r.UsuarioId == usuario.Id && r.Fecha == fecha, ct);
        if (resumen is null)
        {
            resumen = ResumenDiario.Crear(usuario.Id, fecha);
            db.ResumenesDiarios.Add(resumen);
        }

        resumen.Actualizar(total, comidas.Count, perfil?.KcalObjetivo, perfil?.ProteinaObjetivoG, reloj.Ahora);
        await db.SaveChangesAsync(ct);
    }
}
