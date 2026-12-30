using System.Net;
using System.Text;
using FluentAssertions;
using Formio.Api.Configuracion;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Formio.Application.UnitTests;

/// <summary>
/// El rate limit del login cuenta por la IP del cliente aunque el pedido llegue por nginx (gateway de Docker) o por el
/// BFF de la web (contenedor en formio-net), y un cliente no puede abrirse cupos nuevos falsificando X-Forwarded-For.
/// </summary>
public sealed class IpDetrasDelProxyTests
{
    private static int numero;

    private static async Task<int> Login(TestServer servidor, string remota, string? reenviada)
    {
        var email = $"nadie{Interlocked.Increment(ref numero)}@formio.test";
        var contexto = await servidor.SendAsync(c =>
        {
            c.Connection.RemoteIpAddress = IPAddress.Parse(remota);
            c.Request.Method = HttpMethods.Post;
            c.Request.Path = "/api/auth/login";
            c.Request.ContentType = "application/json";
            if (reenviada is not null)
            {
                c.Request.Headers["X-Forwarded-For"] = reenviada;
            }

            c.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes($$"""{"email":"{{email}}","password":"incorrecta-1"}"""));
        });
        return contexto.Response.StatusCode;
    }

    [Fact]
    public async Task Detras_del_proxy_cada_cliente_tiene_su_propio_cupo()
    {
        await using var s = await ServidorPrueba.CrearAsync();
        const string web = "172.18.0.7";

        for (var i = 0; i < Politicas.LoginsPorMinutoPorIp; i++)
        {
            (await Login(s.Servidor, web, "203.0.113.1")).Should().Be(StatusCodes.Status401Unauthorized);
        }

        (await Login(s.Servidor, web, "203.0.113.1")).Should().Be(StatusCodes.Status429TooManyRequests);
        (await Login(s.Servidor, web, "203.0.113.2")).Should().Be(StatusCodes.Status401Unauthorized, "otro cliente detrás del mismo proxy");
        (await Login(s.Servidor, "::ffff:172.17.0.1", "198.51.100.9")).Should().Be(StatusCodes.Status401Unauthorized, "nginx por el gateway de Docker");
    }

    [Fact]
    public async Task Vale_la_ultima_IP_que_puso_el_proxy_y_no_la_que_manda_el_cliente()
    {
        await using var s = await ServidorPrueba.CrearAsync();

        for (var i = 0; i < Politicas.LoginsPorMinutoPorIp; i++)
        {
            (await Login(s.Servidor, "127.0.0.1", $"10.9.9.{i}, 203.0.113.5")).Should().Be(StatusCodes.Status401Unauthorized);
        }

        (await Login(s.Servidor, "127.0.0.1", "1.2.3.4, 203.0.113.5")).Should().Be(StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public async Task Desde_una_IP_que_no_es_proxy_se_ignora_X_Forwarded_For()
    {
        await using var s = await ServidorPrueba.CrearAsync();

        for (var i = 0; i < Politicas.LoginsPorMinutoPorIp; i++)
        {
            (await Login(s.Servidor, "203.0.113.50", $"198.51.100.{i}")).Should().Be(StatusCodes.Status401Unauthorized);
        }

        (await Login(s.Servidor, "203.0.113.50", "198.51.100.200")).Should().Be(StatusCodes.Status429TooManyRequests);
    }
}
