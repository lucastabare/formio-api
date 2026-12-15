using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Domain.Comunes;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class ImportacionEjerciciosTests
{
    private static EjercicioExterno Externo(string id, int pasos = 2, int largoPaso = 40) => new(
        id, $"Exercise {id}", ["quadriceps"], [], "machine", "beginner", "strength", "compound",
        Enumerable.Range(1, pasos).Select(i => $"Step {i} " + new string('x', largoPaso)).ToList(),
        [$"{id}/0.jpg", $"{id}/1.jpg"]);

    // Null-safe: NSubstitute ejecuta la configuración anterior al reconfigurar el doble con argumentos default.
    private static List<string> Traducir(IReadOnlyList<string>? textos) => textos?.Select(t => "ES " + t).ToList() ?? [];

    private static async Task<Entorno> Preparar(params EjercicioExterno[] catalogo)
    {
        var e = await new Entorno().ConPropietario();
        e.Almacen.EstaConfigurado.Returns(true);
        e.Catalogo.Fuente.Returns("free-exercise-db");
        e.Catalogo.ObtenerCatalogoAsync(default).ReturnsForAnyArgs(catalogo);
        e.Catalogo.DescargarImagenAsync(default!, default).ReturnsForAnyArgs(_ => new MemoryStream([1, 2, 3]));
        e.Ia.EstaConfigurado.Returns(true);
        e.Ia.TraducirAsync(default!, default).ReturnsForAnyArgs(c => TraduccionIa.Exito(Traducir(c.Arg<IReadOnlyList<string>>())));
        return e;
    }

    [Fact]
    public async Task Importa_traduce_y_reporta_el_progreso()
    {
        await using var e = await Preparar(Externo("Leg_Press"), Externo("Plank"));

        var resumen = (await e.Enviar(new ImportarEjerciciosComando("42"))).Valor();

        resumen.Should().BeEquivalentTo(new { Total = 2, Nuevos = 2, Actualizados = 0, ImagenesSubidas = 4, Traducidos = 2, SinTraducir = 0, Errores = 0 });
        var ejercicios = await e.Leer(db => db.Ejercicios.OrderBy(x => x.IdExterno).ToListAsync());
        ejercicios[0].InstruccionesEs.Should().Be("ES Step 1 " + new string('x', 40) + "\nES Step 2 " + new string('x', 40),
            "cada paso se traduce por separado y se vuelve a unir");
        ejercicios.Should().OnlyContain(x => x.Imagen1Key != null && x.Imagen2Key != null);
        e.Importaciones.Received().Reportar("42", Arg.Is<ProgresoImportacion>(p => p.Etapa == "terminado" && p.Procesados == 2));
    }

    [Fact]
    public async Task Es_idempotente_actualiza_sin_resubir_imagenes_ni_retraducir()
    {
        await using var e = await Preparar(Externo("Leg_Press"));
        await e.Enviar(new ImportarEjerciciosComando());
        e.Almacen.ExisteAsync(default!, default).ReturnsForAnyArgs(true);
        e.Ia.ClearReceivedCalls();

        var resumen = (await e.Enviar(new ImportarEjerciciosComando())).Valor();

        resumen.Should().BeEquivalentTo(new { Nuevos = 0, Actualizados = 1, ImagenesSubidas = 0, Traducidos = 0, SinTraducir = 0 });
        (await e.Leer(db => db.Ejercicios.CountAsync())).Should().Be(1);
        await e.Ia.DidNotReceiveWithAnyArgs().TraducirAsync(default!, default);
    }

    [Fact]
    public async Task Respeta_el_Retry_After_del_rate_limit_y_reintenta()
    {
        await using var e = await Preparar(Externo("Plank"));
        var llamadas = 0;
        e.Ia.TraducirAsync(default!, default).ReturnsForAnyArgs(c => ++llamadas == 1
            ? TraduccionIa.Falla(EstadoTraduccionIa.LimitePorMinuto, "429", TimeSpan.FromSeconds(37))
            : TraduccionIa.Exito(Traducir(c.Arg<IReadOnlyList<string>>())));

        var resumen = (await e.Enviar(new ImportarEjerciciosComando("7"))).Valor();

        resumen.Traducidos.Should().Be(1);
        await e.Espera.Received(1).EsperarAsync(TimeSpan.FromSeconds(37), Arg.Any<CancellationToken>());
        e.Importaciones.Received().Reportar("7", Arg.Is<ProgresoImportacion>(p => p.Etapa == "esperandoLimiteIa"));
    }

    [Fact]
    public async Task Si_la_IA_no_esta_disponible_reintenta_con_espera_creciente_y_deja_en_ingles()
    {
        await using var e = await Preparar(Externo("Plank"));
        e.Ia.TraducirAsync(default!, default).ReturnsForAnyArgs(TraduccionIa.Falla(EstadoTraduccionIa.NoDisponible, "503"));

        var resumen = (await e.Enviar(new ImportarEjerciciosComando())).Valor();

        resumen.Should().BeEquivalentTo(new { Nuevos = 1, Traducidos = 0, SinTraducir = 1 });
        await e.Ia.ReceivedWithAnyArgs(TraductorEjercicios.MaxIntentos).TraducirAsync(default!, default);
        await e.Espera.Received(1).EsperarAsync(TimeSpan.FromSeconds(5), Arg.Any<CancellationToken>());
        await e.Espera.Received(1).EsperarAsync(TimeSpan.FromSeconds(80), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Con_el_cupo_mensual_agotado_deja_de_llamar_a_la_IA()
    {
        await using var e = await Preparar(Enumerable.Range(1, 60).Select(i => Externo($"E{i}")).ToArray());
        e.Ia.TraducirAsync(default!, default).ReturnsForAnyArgs(TraduccionIa.Falla(EstadoTraduccionIa.CupoMensualAgotado, "429"));

        var resumen = (await e.Enviar(new ImportarEjerciciosComando())).Valor();

        resumen.Should().BeEquivalentTo(new { Total = 60, Nuevos = 60, Traducidos = 0, SinTraducir = 60 });
        await e.Ia.ReceivedWithAnyArgs(1).TraducirAsync(default!, default);
    }

    [Fact]
    public async Task Arma_pedidos_chicos_dentro_de_los_limites_de_la_IA()
    {
        await using var e = await Preparar(Enumerable.Range(1, 25).Select(i => Externo($"E{i}", pasos: 6, largoPaso: 300)).ToArray());

        (await e.Enviar(new ImportarEjerciciosComando())).Valor().Traducidos.Should().Be(25);

        var pedidos = e.Ia.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IClienteIa.TraducirAsync))
            .Select(c => (IReadOnlyList<string>)c.GetArguments()[0]!)
            .ToList();
        pedidos.Should().HaveCountGreaterThan(1).And.OnlyContain(p =>
            p.Count <= TraductorEjercicios.MaxTextosPorPedido && p.Sum(t => t.Length) <= TraductorEjercicios.MaxCaracteresPorPedido);
    }

    [Fact]
    public async Task Encolar_devuelve_la_importacion_en_curso_salvo_que_se_fuerce()
    {
        await using var e = await Preparar();
        e.Importaciones.UltimoJobId().Returns("10");
        e.Importaciones.Obtener("10").Returns(new InfoImportacion("10", EstadoImportacion.Procesando, null, null, null, null, null));
        e.Importaciones.Encolar().Returns("11");

        (await e.Enviar(new EncolarImportacionEjerciciosComando())).Valor()
            .Should().Be(new ImportacionEncoladaDto("10", true, "/api/admin/ejercicios/importar/10"));
        (await e.Enviar(new EncolarImportacionEjerciciosComando(Forzar: true))).Valor()
            .Should().Be(new ImportacionEncoladaDto("11", false, "/api/admin/ejercicios/importar/11"));
    }

    [Fact]
    public async Task La_ultima_importacion_terminada_permite_encolar_otra_y_sin_importaciones_da_404()
    {
        await using var e = await Preparar();
        e.Importaciones.UltimoJobId().Returns("10");
        e.Importaciones.Obtener("10").Returns(new InfoImportacion("10", EstadoImportacion.Terminada, null, null, null, null, null));
        e.Importaciones.Encolar().Returns("11");

        (await e.Enviar(new EncolarImportacionEjerciciosComando())).Valor().JobId.Should().Be("11");
        (await e.Enviar(new ObtenerImportacionEjerciciosConsulta("99"))).Error.Codigo.Should().Be(CodigosError.ImportacionNoEncontrada);
    }
}
