using System.Text.Json;
using FluentValidation;
using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Plan;
using Formio.Domain.Calculos;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Formio.Application.Funcionalidades.Coach;

public sealed record RespuestaCoachDto(Guid ConversacionId, Guid MensajeId, string Respuesta, DateTime FechaHora, RecetaIa? Receta);

public sealed record EnviarMensajeCoachComando(Guid? ConversacionId, string Texto) : IRequest<Result<RespuestaCoachDto>>;

public sealed class EnviarMensajeCoachValidador : AbstractValidator<EnviarMensajeCoachComando>
{
    public EnviarMensajeCoachValidador() => RuleFor(x => x.Texto).NotEmpty().MaximumLength(2000);
}

public sealed class EnviarMensajeCoachHandler(
    IFormioDbContext db,
    IClienteIa ia,
    ConstructorContextoCoach constructor,
    IReloj reloj,
    IUsuarioActual usuario,
    OpcionesCoach opciones) : IRequestHandler<EnviarMensajeCoachComando, Result<RespuestaCoachDto>>
{
    public const int MensajesDeHistorial = 10;

    /// <summary>Mensajes que el usuario mandó hoy (hora de Córdoba), en todas sus conversaciones.</summary>
    private Task<int> MensajesDeHoyAsync(CancellationToken ct)
    {
        var desde = reloj.Hoy.ToDateTime(TimeOnly.MinValue);
        var hasta = desde.AddDays(1);
        var conversaciones = db.ConversacionesCoach.Where(c => c.UsuarioId == usuario.Id).Select(c => c.Id);
        return db.MensajesCoach.AsNoTracking()
            .CountAsync(m => conversaciones.Contains(m.ConversacionId) && m.Rol == RolMensaje.Usuario && m.FechaHora >= desde && m.FechaHora < hasta, ct);
    }

    public async Task<Result<RespuestaCoachDto>> Handle(EnviarMensajeCoachComando request, CancellationToken cancellationToken)
    {
        if (!ia.EstaConfigurado)
        {
            return Error.NoDisponible(CodigosError.IaNoDisponible, "El coach no está disponible: falta configurar la IA.");
        }

        if (!usuario.EsAdmin && await MensajesDeHoyAsync(cancellationToken) >= opciones.LimiteDiario)
        {
            return Error.DemasiadasSolicitudes(CodigosError.LimiteCoach, "Llegaste al límite de mensajes de hoy. Mañana seguimos.");
        }

        ConversacionCoach? conversacion = null;
        var historial = new List<MensajeHistorialIa>();
        if (request.ConversacionId is { } id)
        {
            conversacion = await db.ConversacionesCoach.FirstOrDefaultAsync(c => c.Id == id && c.UsuarioId == usuario.Id, cancellationToken);
            if (conversacion is null)
            {
                return Error.NoEncontrado(CodigosError.ConversacionNoEncontrada, "No existe esa conversación.");
            }

            var ultimos = await db.MensajesCoach.AsNoTracking()
                .Where(m => m.ConversacionId == id)
                .OrderByDescending(m => m.FechaHora)
                .Take(MensajesDeHistorial)
                .ToListAsync(cancellationToken);
            historial.AddRange(ultimos.OrderBy(m => m.FechaHora)
                .Select(m => new MensajeHistorialIa(m.Rol == RolMensaje.Usuario ? "usuario" : "coach", m.Texto)));
        }

        var contexto = await constructor.ConstruirAsync(cancellationToken);
        var respuesta = await ia.ConversarAsync(new SolicitudCoachIa(request.Texto.Trim(), historial, contexto), cancellationToken);
        if (respuesta.EsFallido)
        {
            return respuesta.Error;
        }

        var ahora = reloj.Ahora;
        if (conversacion is null)
        {
            conversacion = ConversacionCoach.Iniciar(request.Texto, ahora);
            db.ConversacionesCoach.Add(conversacion);
        }

        db.MensajesCoach.Add(conversacion.Agregar(RolMensaje.Usuario, request.Texto, ahora));
        var receta = respuesta.Value.Receta;
        var mensaje = conversacion.Agregar(RolMensaje.Coach, respuesta.Value.Respuesta, reloj.Ahora, SerializadorReceta.Serializar(receta));
        db.MensajesCoach.Add(mensaje);
        await db.SaveChangesAsync(cancellationToken);
        return new RespuestaCoachDto(conversacion.Id, mensaje.Id, mensaje.Texto, mensaje.FechaHora, receta);
    }
}

public sealed class ConstructorContextoCoach(IFormioDbContext db, ServicioRutinaDelDia rutinas, IReloj reloj, IUsuarioActual usuario)
{
    public async Task<ContextoCoachIa> ConstruirAsync(CancellationToken ct)
    {
        var hoy = reloj.Hoy;
        var uid = usuario.Id;
        var perfil = await db.PerfilAsync(uid, ct);
        var noConsumidos = await db.AlimentosNoConsumidos.AsNoTracking().Where(a => a.UsuarioId == uid).OrderBy(a => a.Orden).ToListAsync(ct);
        var desde = hoy.AddDays(-21);
        var pesajes = await db.Pesajes.AsNoTracking().Where(p => p.UsuarioId == uid && p.Fecha >= desde)
            .Select(p => new { p.FechaHora, p.PesoKg }).ToListAsync(ct);
        var tendencia = AnalizadorPesos.TendenciaSemanal(AnalizadorPesos.Diarios(pesajes.Select(p => (p.FechaHora, p.PesoKg))));
        var resumen = await db.ResumenesDiarios.AsNoTracking().FirstOrDefaultAsync(r => r.UsuarioId == uid && r.Fecha == hoy, ct);
        var tiposHoy = await db.Comidas.AsNoTracking().Where(c => c.UsuarioId == uid && c.Fecha == hoy).OrderBy(c => c.Tipo).Select(c => c.Tipo).ToListAsync(ct);
        var rutina = await rutinas.ResolverAsync(hoy, ct);
        var racha = await db.Rachas.AsNoTracking().FirstOrDefaultAsync(r => r.UsuarioId == uid && r.Tipo == TipoRacha.Gym, ct);

        return new ContextoCoachIa(
            hoy,
            perfil is null ? null : new PerfilCoachIa(
                perfil.Edad,
                perfil.Sexo is { } sexo ? Nombre(sexo) : null,
                perfil.AlturaCm,
                Nombre(perfil.NivelActividad),
                perfil.PesoObjetivoKg,
                perfil.RitmoObjetivoKgSemana,
                perfil.Imc,
                perfil.TmbKcal,
                perfil.TdeeKcal,
                perfil.KcalObjetivo,
                perfil.ProteinaObjetivoG,
                perfil.PorcentajeGrasa),
            noConsumidos.Select(a => new AlimentoNoConsumidoIa(a.Nombre, a.Excepciones)).ToList(),
            new PesoCoachIa(perfil?.PesoActualKg, perfil?.PesoInicialKg, tendencia, perfil?.KgBajados),
            new HoyCoachIa(
                resumen?.KcalConsumidas ?? 0,
                perfil?.KcalObjetivo,
                resumen?.ProteinaG ?? 0,
                perfil?.ProteinaObjetivoG,
                tiposHoy.Distinct().Select(Nombre).ToList()),
            new RutinaHoyCoachIa(
                Nombre(rutina.TipoDia),
                rutina.Rutina?.Codigo,
                rutina.Rutina?.Nombre,
                rutina.Semana,
                rutina.Ejercicios.Select(e => e.Nombre).ToList(),
                rutina.EstadoSesion == EstadoSesion.Completada),
            new RachaCoachIa(racha?.Actual ?? 0, racha?.Mejor ?? 0));
    }

    /// <summary>Los enums viajan a la IA igual que en la API: camelCase (<c>ligero</c>, <c>muyActivo</c>, <c>fuerza</c>).</summary>
    private static string Nombre<T>(T valor) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(valor.ToString());
}

internal static class SerializadorReceta
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static string? Serializar(RecetaIa? receta) => receta is null ? null : JsonSerializer.Serialize(receta, Json);

    public static RecetaIa? Leer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RecetaIa>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed class ConversacionResumenDto
{
    public Guid Id { get; init; }
    public string Titulo { get; init; } = string.Empty;
    public DateTime FechaUltimoMensaje { get; init; }
}

public sealed record ListarConversacionesConsulta : IRequest<Result<IReadOnlyList<ConversacionResumenDto>>>;

public sealed class ListarConversacionesHandler(ILectura lectura, IUsuarioActual usuario)
    : IRequestHandler<ListarConversacionesConsulta, Result<IReadOnlyList<ConversacionResumenDto>>>
{
    private const string Sql = "SELECT `Id`, `Titulo`, `FechaUltimoMensaje` FROM `ConversacionesCoach` WHERE `UsuarioId` = @UsuarioId ORDER BY `FechaUltimoMensaje` DESC LIMIT 100";

    public async Task<Result<IReadOnlyList<ConversacionResumenDto>>> Handle(ListarConversacionesConsulta request, CancellationToken cancellationToken) =>
        Result.Exito(await lectura.ListarAsync<ConversacionResumenDto>(Sql, new { UsuarioId = usuario.Id }, cancellationToken));
}

public sealed record MensajeCoachDto(Guid Id, RolMensaje Rol, string Texto, DateTime FechaHora, RecetaIa? Receta);

internal sealed class MensajeCoachFila
{
    public Guid Id { get; init; }
    public RolMensaje Rol { get; init; }
    public string Texto { get; init; } = string.Empty;
    public DateTime FechaHora { get; init; }
    public string? RecetaJson { get; init; }
}

public sealed record ConversacionDto(Guid Id, string Titulo, IReadOnlyList<MensajeCoachDto> Mensajes);

public sealed record ObtenerConversacionConsulta(Guid Id) : IRequest<Result<ConversacionDto>>;

public sealed class ObtenerConversacionHandler(ILectura lectura, IUsuarioActual usuario) : IRequestHandler<ObtenerConversacionConsulta, Result<ConversacionDto>>
{
    public async Task<Result<ConversacionDto>> Handle(ObtenerConversacionConsulta request, CancellationToken cancellationToken)
    {
        var conversacion = await lectura.PrimeroAsync<ConversacionResumenDto>(
            "SELECT `Id`, `Titulo`, `FechaUltimoMensaje` FROM `ConversacionesCoach` WHERE `Id` = @Id AND `UsuarioId` = @UsuarioId",
            new { request.Id, UsuarioId = usuario.Id },
            cancellationToken);
        if (conversacion is null)
        {
            return Error.NoEncontrado(CodigosError.ConversacionNoEncontrada, "No existe esa conversación.");
        }

        var filas = await lectura.ListarAsync<MensajeCoachFila>(
            "SELECT `Id`, `Rol`, `Texto`, `FechaHora`, `RecetaJson` FROM `MensajesCoach` WHERE `ConversacionId` = @Id ORDER BY `FechaHora`, `Rol`",
            new { request.Id },
            cancellationToken);
        var mensajes = filas
            .Select(f => new MensajeCoachDto(f.Id, f.Rol, f.Texto, f.FechaHora, SerializadorReceta.Leer(f.RecetaJson)))
            .ToList();
        return new ConversacionDto(conversacion.Id, conversacion.Titulo, mensajes);
    }
}
