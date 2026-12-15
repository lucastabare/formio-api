using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Formio.Api.Configuracion;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Coach;
using Formio.Application.Funcionalidades.Plan;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Ia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class ClienteTallerYaIaTests
{
    private const string Clave = "clave-del-cliente-formio-de-32-caracteres";

    private sealed class ServidorFalso(HttpStatusCode estado, string respuesta, int? retryAfterSeg = null) : HttpMessageHandler
    {
        public HttpRequestMessage? Pedido { get; private set; }

        public JsonNode? Cuerpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedido = request;
            Cuerpo = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var mensaje = new HttpResponseMessage(estado) { Content = new StringContent(respuesta, Encoding.UTF8, "application/json") };
            if (retryAfterSeg is { } segundos)
            {
                mensaje.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(segundos));
            }

            return mensaje;
        }
    }

    private static (ClienteTallerYaIa Cliente, ServidorFalso Servidor) Crear(string respuesta, HttpStatusCode estado = HttpStatusCode.OK, int? retryAfterSeg = null)
    {
        var servidor = new ServidorFalso(estado, respuesta, retryAfterSeg);
        var http = new HttpClient(servidor) { BaseAddress = new Uri("http://tallerya-ia:8000/") };
        var opciones = new OpcionesIa { Url = "http://tallerya-ia:8000", ApiKey = Clave };
        return (new ClienteTallerYaIa(http, opciones, NullLogger<ClienteTallerYaIa>.Instance), servidor);
    }

    private static SolicitudCoachIa Solicitud() => new(
        "¿Qué ceno hoy?",
        [new MensajeHistorialIa("usuario", "hola"), new MensajeHistorialIa("coach", "¡Hola!")],
        new ContextoCoachIa(
            new DateOnly(2026, 12, 14),
            new PerfilCoachIa(38, "masculino", 178, "ligero", 85, 0.5m, 33.1m, 1978, 2719, 2170, 136, null),
            [new AlimentoNoConsumidoIa("Palta", []), new AlimentoNoConsumidoIa("Pescados", ["merluza", "salmón", "atún"])],
            new PesoCoachIa(105.2m, 110, null, 4.8m),
            new HoyCoachIa(1200, 2170, 80, 136, ["desayuno", "almuerzo"]),
            new RutinaHoyCoachIa("fuerza", "A", "Cuerpo completo A", 3, ["Prensa de piernas"], false),
            new RachaCoachIa(4, 6)));

    [Fact]
    public async Task Coach_manda_el_token_la_ruta_y_el_contexto_anidado_del_contrato()
    {
        var (cliente, servidor) = Crear("""{ "respuesta": "Te quedan unas 970 kcal." }""");

        var resultado = await cliente.ConversarAsync(Solicitud(), CancellationToken.None);

        resultado.Valor().Should().Be(new RespuestaCoachIa("Te quedan unas 970 kcal.", null));
        servidor.Pedido!.Method.Should().Be(HttpMethod.Post);
        servidor.Pedido.RequestUri!.AbsolutePath.Should().Be("/v1/formio/coach");
        servidor.Pedido.Headers.GetValues("X-Servicio-Token").Should().Equal(Clave);
        servidor.Pedido.Headers.Contains("X-Trace-Id").Should().BeTrue();

        var cuerpo = servidor.Cuerpo!;
        cuerpo["mensaje"]!.GetValue<string>().Should().Be("¿Qué ceno hoy?");
        cuerpo["historial"]![1]!["rol"]!.GetValue<string>().Should().Be("coach");
        var contexto = cuerpo["contexto"]!;
        contexto["fecha"]!.GetValue<string>().Should().Be("2026-12-14");
        contexto["perfil"]!["nivelActividad"]!.GetValue<string>().Should().Be("ligero");
        contexto["alimentosNoConsumidos"]![1]!["nombre"]!.GetValue<string>().Should().Be("Pescados");
        contexto["alimentosNoConsumidos"]![1]!["excepciones"]!.AsArray().Select(e => e!.GetValue<string>())
            .Should().Equal("merluza", "salmón", "atún");
        contexto["alimentosNoConsumidos"]![0]!["excepciones"]!.AsArray().Should().BeEmpty();
        contexto["hoy"]!["kcalConsumidas"]!.GetValue<decimal>().Should().Be(1200);
        contexto["rutinaHoy"]!["tipoDia"]!.GetValue<string>().Should().Be("fuerza");
        contexto["racha"]!["mejor"]!.GetValue<int>().Should().Be(6);
        contexto["peso"]!.AsObject().ContainsKey("tendenciaSemanalKg").Should().BeFalse("los nulos no se mandan");
    }

    [Fact]
    public async Task Coach_devuelve_la_receta_cuando_viene()
    {
        var (cliente, _) = Crear("""
            {
              "respuesta": "Te propongo pollo al horno.",
              "receta": {
                "nombre": "Pollo al horno con calabaza",
                "ingredientes": [ { "nombre": "pechuga de pollo", "cantidad": "200 g" }, { "nombre": "calabaza", "cantidad": "250 g" } ],
                "pasos": ["Precalentar el horno.", "Hornear 35 minutos."],
                "kcalAprox": 520,
                "proteinaAprox": 48.25
              }
            }
            """);

        var receta = (await cliente.ConversarAsync(Solicitud(), CancellationToken.None)).Valor().Receta;

        receta.Should().NotBeNull();
        receta!.Nombre.Should().Be("Pollo al horno con calabaza");
        receta.Ingredientes.Should().Equal(new IngredienteIa("pechuga de pollo", "200 g"), new IngredienteIa("calabaza", "250 g"));
        receta.Pasos.Should().HaveCount(2);
        receta.KcalAprox.Should().Be(520);
        receta.ProteinaAprox.Should().Be(48.2m);
    }

    [Fact]
    public async Task Una_receta_mal_formada_se_descarta_sin_perder_la_respuesta()
    {
        var (cliente, _) = Crear("""{ "respuesta": "Algo liviano.", "receta": { "nombre": "Ensalada", "kcalAprox": "mucho" } }""");

        (await cliente.ConversarAsync(Solicitud(), CancellationToken.None)).Valor()
            .Should().Be(new RespuestaCoachIa("Algo liviano.", null));
    }

    [Fact]
    public async Task Estimar_manda_texto_y_alimentos_no_consumidos_con_excepciones()
    {
        var (cliente, servidor) = Crear("""
            { "items": [ { "descripcion": "Huevo", "gramos": 100, "kcal": 143, "proteinaG": 12.6, "carbohidratosG": 0.7, "grasaG": 9.5 } ], "totalKcal": 143 }
            """);

        var items = (await cliente.EstimarComidaAsync("2 huevos", [new AlimentoNoConsumidoIa("Pescados", ["merluza"])], CancellationToken.None)).Valor();

        items.Should().Equal(new ItemEstimadoIa("Huevo", 100, 143, 12.6m, 0.7m, 9.5m));
        servidor.Pedido!.RequestUri!.AbsolutePath.Should().Be("/v1/formio/comidas/estimar");
        servidor.Cuerpo!["texto"]!.GetValue<string>().Should().Be("2 huevos");
        servidor.Cuerpo["alimentosNoConsumidos"]![0]!["excepciones"]![0]!.GetValue<string>().Should().Be("merluza");
    }

    [Fact]
    public async Task Traducir_pide_es_AR()
    {
        var (cliente, servidor) = Crear("""{ "traducciones": ["Sentate en la máquina."] }""");

        var traduccion = await cliente.TraducirAsync(["Sit on the machine."], CancellationToken.None);

        traduccion.Estado.Should().Be(EstadoTraduccionIa.Ok);
        traduccion.Traducciones.Should().Equal("Sentate en la máquina.");
        servidor.Pedido!.RequestUri!.AbsolutePath.Should().Be("/v1/formio/traducir");
        servidor.Cuerpo!["idioma"]!.GetValue<string>().Should().Be("es-AR");
    }

    [Fact]
    public async Task Traducir_con_429_por_minuto_devuelve_el_Retry_After()
    {
        var (cliente, _) = Crear("""{ "codigo": "IA_LIMITE_MINUTO", "mensaje": "Esperá." }""", HttpStatusCode.TooManyRequests, retryAfterSeg: 37);

        var traduccion = await cliente.TraducirAsync(["Hi"], CancellationToken.None);

        traduccion.Should().BeEquivalentTo(new { Estado = EstadoTraduccionIa.LimitePorMinuto, ReintentarEn = (TimeSpan?)TimeSpan.FromSeconds(37) });
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, """{ "codigo": "IA_LIMITE_MENSUAL", "mensaje": "..." }""", EstadoTraduccionIa.CupoMensualAgotado)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{ "codigo": "IA_NO_DISPONIBLE", "mensaje": "..." }""", EstadoTraduccionIa.NoDisponible)]
    [InlineData(HttpStatusCode.BadGateway, """{ "codigo": "IA_RESPUESTA_INVALIDA", "mensaje": "..." }""", EstadoTraduccionIa.NoDisponible)]
    [InlineData(HttpStatusCode.Unauthorized, """{ "detail": "No autorizado" }""", EstadoTraduccionIa.Rechazado)]
    public async Task Traducir_clasifica_los_errores_de_la_IA(HttpStatusCode estado, string cuerpo, EstadoTraduccionIa esperado)
    {
        var (cliente, _) = Crear(cuerpo, estado);

        (await cliente.TraducirAsync(["Hi"], CancellationToken.None)).Estado.Should().Be(esperado);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, """{ "codigo": "IA_LIMITE_MINUTO", "mensaje": "Esperá un minuto." }""")]
    [InlineData(HttpStatusCode.Unauthorized, """{ "detail": "No autorizado" }""")]
    [InlineData(HttpStatusCode.BadGateway, """{ "codigo": "IA_RESPUESTA_INVALIDA", "mensaje": "..." }""")]
    public async Task Los_errores_de_la_IA_se_traducen_a_IA_NO_DISPONIBLE(HttpStatusCode estado, string cuerpo)
    {
        var (cliente, _) = Crear(cuerpo, estado);

        var resultado = await cliente.ConversarAsync(Solicitud(), CancellationToken.None);

        resultado.Error.Should().BeEquivalentTo(new { Tipo = TipoError.NoDisponible, Codigo = CodigosError.IaNoDisponible });
    }
}

public sealed class CoachTests
{
    private static readonly RecetaIa Receta = new("Pollo al horno", [new IngredienteIa("pollo", "200 g")], ["Hornear."], 520, 48);

    [Fact]
    public async Task Reenvia_y_guarda_la_receta_y_arma_el_contexto_del_contrato()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Guardar(db => db.AlimentosNoConsumidos.Add(AlimentoNoConsumido.Crear("Pescados", ["merluza", "salmón", "atún"], 1)));
        e.Ia.EstaConfigurado.Returns(true);
        e.Ia.ConversarAsync(default!, default).ReturnsForAnyArgs(Result.Exito(new RespuestaCoachIa("Probá esto.", Receta)));

        var respuesta = (await e.Enviar(new EnviarMensajeCoachComando(null, "¿Qué ceno?"))).Valor();

        respuesta.Receta.Should().BeEquivalentTo(Receta);
        var guardado = await e.Leer(db => db.MensajesCoach.SingleAsync(m => m.Rol == RolMensaje.Coach));
        SerializadorReceta.Leer(guardado.RecetaJson).Should().BeEquivalentTo(Receta);
        (await e.Leer(db => db.MensajesCoach.SingleAsync(m => m.Rol == RolMensaje.Usuario))).RecetaJson.Should().BeNull();

        var solicitud = (SolicitudCoachIa)e.Ia.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IClienteIa.ConversarAsync)).GetArguments()[0]!;
        solicitud.Contexto.Perfil!.NivelActividad.Should().Be("ligero");
        solicitud.Contexto.Perfil.Sexo.Should().Be("masculino");
        solicitud.Contexto.AlimentosNoConsumidos.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new AlimentoNoConsumidoIa("Pescados", ["merluza", "salmón", "atún"]));
        solicitud.Contexto.RutinaHoy.TipoDia.Should().Be("descanso", "todavía no hay plan");
    }

    [Fact]
    public async Task Sin_receta_responde_igual()
    {
        await using var e = await new Entorno().ConPropietario();
        e.Ia.EstaConfigurado.Returns(true);
        e.Ia.ConversarAsync(default!, default).ReturnsForAnyArgs(Result.Exito(new RespuestaCoachIa("¡Vamos!", null)));

        var respuesta = (await e.Enviar(new EnviarMensajeCoachComando(null, "Hoy no tengo ganas"))).Valor();

        respuesta.Receta.Should().BeNull();
        (await e.Leer(db => db.MensajesCoach.SingleAsync(m => m.Rol == RolMensaje.Coach))).RecetaJson.Should().BeNull();
    }
}

public sealed class ModificarPesoTests
{
    [Fact]
    public async Task Editar_un_pesaje_recalcula_el_progreso()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Enviar(new RegistrarPesoComando(Entorno.Lunes.AddDays(-1), 110m, null));
        var hoy = (await e.Enviar(new RegistrarPesoComando(null, 108m, null))).Valor();

        var editado = (await e.Enviar(new ModificarPesoComando(hoy.Id, null, 104.5m, "corregido"))).Valor();

        editado.Should().BeEquivalentTo(new { hoy.FechaHora, PesoKg = 104.5m, Nota = "corregido" });
        (await e.Perfil()).Should().BeEquivalentTo(new { PesoActualKg = 104.5m, PesoMinimoKg = 104.5m, KgBajados = 5.5m });
    }

    [Fact]
    public async Task Mover_un_pesaje_a_hoy_cumple_el_recordatorio_de_hoy()
    {
        await using var e = await new Entorno().ConPropietario();
        var ayer = (await e.Enviar(new RegistrarPesoComando(Entorno.Lunes.AddDays(-1), 110m, null))).Valor();

        await e.Enviar(new ModificarPesoComando(ayer.Id, Entorno.Lunes.AddHours(-1), 110m, null));

        (await e.Leer(db => db.Recordatorios.SingleAsync())).Should().BeEquivalentTo(new { Fecha = e.Reloj.Hoy, Estado = EstadoRecordatorio.Cumplido });
    }

    [Fact]
    public async Task Un_pesaje_inexistente_da_404_y_uno_invalido_400()
    {
        await using var e = await new Entorno().ConPropietario();

        (await e.Enviar(new ModificarPesoComando(Guid.NewGuid(), null, 100m, null))).Error.Codigo.Should().Be(CodigosError.PesajeNoEncontrado);
        (await e.Enviar(new ModificarPesoComando(Guid.NewGuid(), null, 10m, null))).Error.Tipo.Should().Be(TipoError.Validacion);
    }
}

public sealed class PlanSemanalTests
{
    [Fact]
    public async Task Devuelve_los_7_dias_de_lunes_a_domingo_en_una_llamada()
    {
        await using var e = await new Entorno().ConPropietario();
        (await e.Enviar(new GenerarPlanComando(null))).Valor();

        var semana = (await e.Enviar(new ObtenerPlanSemanalConsulta(new DateOnly(2026, 12, 17)))).Valor();

        semana.Should().BeEquivalentTo(new { Desde = new DateOnly(2026, 12, 14), Hasta = new DateOnly(2026, 12, 20), TienePlan = true });
        semana.Dias.Select(d => d.Fecha).Should().Equal(Enumerable.Range(14, 7).Select(d => new DateOnly(2026, 12, d)));
        semana.Dias.Select(d => d.Rutina?.Codigo ?? d.TipoDia.ToString()).Should()
            .Equal("A", "Descanso", "B", "Descanso", "A", "Descanso", "Descanso");
    }

    [Fact]
    public async Task Sin_fecha_usa_la_semana_de_hoy_y_sin_plan_avisa()
    {
        await using var e = await new Entorno().ConPropietario();
        e.Reloj.Ahora = new DateTime(2026, 12, 20, 12, 0, 0);

        var semana = (await e.Enviar(new ObtenerPlanSemanalConsulta(null))).Valor();

        semana.Desde.Should().Be(new DateOnly(2026, 12, 14));
        semana.TienePlan.Should().BeFalse();
        semana.Dias.Should().HaveCount(7);
    }
}

public sealed class DiasSemanaJsonTests
{
    private sealed record Cuerpo(IReadOnlyList<DiaSemana> DiasGym, DiaSemana? DiaCardio);

    private static readonly JsonSerializerOptions Opciones = Crear();

    private static JsonSerializerOptions Crear()
    {
        var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        ConfiguracionJson.Aplicar(opciones);
        return opciones;
    }

    [Fact]
    public void Se_escriben_en_minuscula_y_sin_tilde() =>
        JsonSerializer.Serialize(new Cuerpo([DiaSemana.Lunes, DiaSemana.Miercoles], DiaSemana.Sabado), Opciones)
            .Should().Be("""{"diasGym":["lunes","miercoles"],"diaCardio":"sabado"}""");

    [Theory]
    [InlineData("""{"diasGym":["miercoles"],"diaCardio":"sabado"}""")]
    [InlineData("""{"diasGym":["miércoles"],"diaCardio":"sábado"}""")]
    [InlineData("""{"diasGym":["Miércoles"],"diaCardio":"SÁBADO"}""")]
    public void Se_leen_con_o_sin_tilde(string json) =>
        JsonSerializer.Deserialize<Cuerpo>(json, Opciones).Should()
            .BeEquivalentTo(new Cuerpo([DiaSemana.Miercoles], DiaSemana.Sabado));

    [Theory]
    [InlineData("""{"diasGym":["3"],"diaCardio":null}""")]
    [InlineData("""{"diasGym":[3],"diaCardio":null}""")]
    [InlineData("""{"diasGym":["feriado"],"diaCardio":null}""")]
    public void Rechaza_numeros_y_nombres_desconocidos(string json) =>
        FluentActions.Invoking(() => JsonSerializer.Deserialize<Cuerpo>(json, Opciones)).Should().Throw<JsonException>();
}
