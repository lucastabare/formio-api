using Formio.Api.Middlewares;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Auth;
using Formio.Application.Funcionalidades.Comidas;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Infrastructure.Configuracion;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class AuthTests
{
    [Fact]
    public async Task Login_con_credenciales_validas_emite_access_y_refresh()
    {
        await using var e = await new Entorno().ConPropietario();

        var tokens = (await e.Enviar(new LoginComando("  YO@formio.test ", Entorno.Password))).Valor();

        tokens.AccessToken.Should().NotBeNullOrWhiteSpace();
        tokens.RefreshToken.Should().NotBeNullOrWhiteSpace();
        var guardado = await e.Leer(db => db.RefreshTokens.SingleAsync());
        guardado.TokenHash.Should().NotBe(tokens.RefreshToken, "solo se guarda el hash");
    }

    [Theory]
    [InlineData(Entorno.Email, "otra-clave-incorrecta")]
    [InlineData("nadie@formio.test", Entorno.Password)]
    public async Task Login_invalido_devuelve_el_mismo_error(string email, string password)
    {
        await using var e = await new Entorno().ConPropietario();

        var resultado = await e.Enviar(new LoginComando(email, password));

        resultado.Error.Should().BeEquivalentTo(new { Tipo = TipoError.NoAutorizado, Codigo = CodigosError.CredencialesInvalidas });
    }

    [Fact]
    public async Task Refresh_rota_el_token_y_reusar_el_viejo_cierra_todas_las_sesiones()
    {
        await using var e = await new Entorno().ConPropietario();
        var login = (await e.Enviar(new LoginComando(Entorno.Email, Entorno.Password))).Valor();

        var rotado = (await e.Enviar(new RefrescarComando(login.RefreshToken))).Valor();
        rotado.RefreshToken.Should().NotBe(login.RefreshToken);

        var reuso = await e.Enviar(new RefrescarComando(login.RefreshToken));
        reuso.Error.Codigo.Should().Be(CodigosError.RefreshReutilizado);
        (await e.Enviar(new RefrescarComando(rotado.RefreshToken))).Error.Codigo.Should().Be(CodigosError.RefreshInvalido);
    }

    [Fact]
    public async Task Logout_revoca_el_refresh()
    {
        await using var e = await new Entorno().ConPropietario();
        var login = (await e.Enviar(new LoginComando(Entorno.Email, Entorno.Password))).Valor();

        (await e.Enviar(new LogoutComando(login.RefreshToken))).EsExitoso.Should().BeTrue();

        (await e.Enviar(new RefrescarComando(login.RefreshToken))).EsFallido.Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_vencido_no_sirve()
    {
        await using var e = await new Entorno().ConPropietario();
        var login = (await e.Enviar(new LoginComando(Entorno.Email, Entorno.Password))).Valor();
        e.Reloj.Ahora = e.Reloj.Ahora.AddDays(31);

        (await e.Enviar(new RefrescarComando(login.RefreshToken))).Error.Codigo.Should().Be(CodigosError.RefreshInvalido);
    }
}

public sealed class EstimarComidaTests
{
    private static readonly IReadOnlyList<Alimento> Catalogo =
    [
        Alimento.Crear(new DatosAlimento("Huevo entero", "Huevos", 155, 13, 1.1m, 11, 0, 50, "unidad"), false),
        Alimento.Crear(new DatosAlimento("Bife de chorizo", "Carnes", 250, 26, 0, 16, null, 200, "bife"), false),
        Alimento.Crear(new DatosAlimento("Arroz blanco cocido", "Cereales", 130, 2.7m, 28, 0.3m, 0.4m, null, null), false),
        Alimento.Crear(new DatosAlimento("Arroz integral cocido", "Cereales", 111, 2.6m, 23, 0.9m, 1.8m, null, null), false),
        Alimento.Crear(new DatosAlimento("Pechuga de pollo", "Carnes", 165, 31, 0, 3.6m, null, null, null), false)
    ];

    [Fact]
    public void El_estimador_local_interpreta_cantidades_y_unidades()
    {
        var items = EstimadorLocal.Estimar("2 huevos, un bife y arroz", Catalogo);

        items.Select(i => (i.Alimento.Nombre, i.Gramos)).Should().Equal(
            ("Huevo entero", 100m),
            ("Bife de chorizo", 200m),
            ("Arroz blanco cocido", EstimadorLocal.PorcionPorDefectoG));
    }

    [Fact]
    public void El_estimador_local_respeta_los_gramos_explicitos()
    {
        var items = EstimadorLocal.Estimar("150 g de pollo", Catalogo);

        items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Gramos = 150m });
        items[0].Alimento.Nombre.Should().Be("Pechuga de pollo");
    }

    [Fact]
    public async Task Sin_IA_estima_con_el_catalogo_y_devuelve_items_editables_sin_guardar()
    {
        await using var e = await new Entorno().ConPropietario();
        e.Ia.EstaConfigurado.Returns(false);
        await e.Guardar(db => db.Alimentos.AddRange(Catalogo));

        var estimacion = (await e.Enviar(new EstimarComidaComando("2 huevos, un bife y arroz"))).Valor();

        estimacion.Origen.Should().Be("catalogo");
        estimacion.Items.Should().HaveCount(3);
        estimacion.Items[0].Kcal.Should().Be(155);
        (await e.Leer(db => db.Comidas.CountAsync())).Should().Be(0);
    }

    [Fact]
    public async Task Con_IA_usa_su_estimacion_y_le_pasa_los_alimentos_que_no_como()
    {
        await using var e = await new Entorno().ConPropietario();
        await e.Guardar(db => db.AlimentosNoConsumidos.Add(AlimentoNoConsumido.Crear("Pescados", ["merluza", "salmón", "atún"], 1)));
        e.Ia.EstaConfigurado.Returns(true);
        e.Ia.EstimarComidaAsync(default!, default!, default).ReturnsForAnyArgs(
            Result.Exito<IReadOnlyList<ItemEstimadoIa>>([new ItemEstimadoIa("Milanesa de carne", 180, 430, 30, 25, 22)]));

        var estimacion = (await e.Enviar(new EstimarComidaComando("una milanesa"))).Valor();

        estimacion.Origen.Should().Be("ia");
        estimacion.Items.Should().ContainSingle(i => i.Descripcion == "Milanesa de carne" && i.Kcal == 430);
        await e.Ia.Received(1).EstimarComidaAsync("una milanesa",
            Arg.Is<IReadOnlyList<AlimentoNoConsumidoIa>>(l => l.Single().Excepciones.Contains("salmón")), Arg.Any<CancellationToken>());
    }
}

public sealed class SeguridadTests
{
    private const string Clave = "clave-de-prueba-123";

    private static async Task<(int Estado, bool PasoAlSiguiente)> Invocar(string ruta, string? clave)
    {
        var siguiente = false;
        var middleware = new ApiKeyMiddleware(_ => { siguiente = true; return Task.CompletedTask; }, Clave);
        var contexto = new DefaultHttpContext();
        contexto.Request.Path = ruta;
        contexto.Response.Body = new MemoryStream();
        if (clave is not null)
        {
            contexto.Request.Headers[ApiKeyMiddleware.Header] = clave;
        }

        await middleware.InvokeAsync(contexto);
        return (contexto.Response.StatusCode, siguiente);
    }

    [Theory]
    [InlineData("/api/perfil", null)]
    [InlineData("/api/perfil", "otra")]
    [InlineData("/api/auth/login", "")]
    public async Task Sin_api_key_valida_responde_401(string ruta, string? clave) =>
        (await Invocar(ruta, clave)).Should().Be((401, false));

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task Health_no_pide_api_key(string ruta) => (await Invocar(ruta, null)).PasoAlSiguiente.Should().BeTrue();

    [Fact]
    public async Task Con_la_api_key_correcta_sigue() => (await Invocar("/api/perfil", Clave)).PasoAlSiguiente.Should().BeTrue();

    [Fact]
    public void Faltan_secrets_obligatorios_y_se_rechazan_valores_debiles()
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [Secretos.DbConnectionString] = "Server=x",
            [Secretos.JwtSecret] = "corta",
            [Secretos.OwnerEmail] = "yo@formio.test",
            [Secretos.OwnerPassword] = "123",
            [Secretos.MinioEndpoint] = "formio-minio:9000",
            [Secretos.IaApiKey] = "k"
        }).Build();

        Secretos.Faltantes(configuracion).Should().HaveCount(5).And.Contain(p => p.StartsWith(Secretos.ApiKey));
    }

    [Fact]
    public void Con_todos_los_secrets_no_falta_nada()
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [Secretos.DbConnectionString] = "Server=x",
            [Secretos.ApiKey] = "api",
            [Secretos.JwtSecret] = new string('j', 40),
            [Secretos.OwnerEmail] = "yo@formio.test",
            [Secretos.OwnerPassword] = "una-clave-larga"
        }).Build();

        Secretos.Faltantes(configuracion).Should().BeEmpty();
    }
}
