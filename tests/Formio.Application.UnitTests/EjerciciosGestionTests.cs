using Formio.Application.Comunes;
using Formio.Application.Funcionalidades.Ejercicios;
using Formio.Domain.Comunes;
using Formio.Domain.Entidades;
using Formio.Domain.Enums;
using Formio.Infrastructure.Almacenamiento;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SkiaSharp;

namespace Formio.Application.UnitTests;

public sealed class EjerciciosGestionTests
{
    private static CrearEjercicioComando Alta(string nombre = "Remo con banda") =>
        new(nombre, "Espalda", ["Bíceps", "Hombros"], "Banda elástica", "Paso 1\nPaso 2");

    private static async Task<Guid> CatalogoAsync(Entorno e)
    {
        var ejercicio = Ejercicio.Crear(new DatosEjercicio("free-exercise-db", "Plank", "Plank", "abdominals", "Abdominales", "lower back",
            "body only", "Peso corporal", "beginner", "strength", null, "Hold the position."), e.Reloj.UtcAhora);
        await e.Guardar(db => db.Ejercicios.Add(ejercicio));
        return ejercicio.Id;
    }

    [Fact]
    public async Task El_admin_crea_globales_y_el_profe_propios_que_solo_ven_el_y_sus_alumnos()
    {
        await using var e = await new Entorno().ConPropietario();
        var profeA = await e.CrearUsuario("a@formio.test", RolUsuario.Profe);
        var profeB = await e.CrearUsuario("b@formio.test", RolUsuario.Profe);
        var alumnoA = await e.CrearUsuario("alumno.a@formio.test", RolUsuario.Alumno, profeA);
        var alumnoB = await e.CrearUsuario("alumno.b@formio.test", RolUsuario.Alumno, profeB);
        e.Lectura.PrimeroAsync<EjercicioFila>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(c => new EjercicioFila { Id = Guid.NewGuid(), Nombre = "x" });

        await e.Enviar(Alta("Global"));
        await e.Como(profeA, RolUsuario.Profe).Enviar(Alta("Propio de A"));

        var ejercicios = await e.Leer(db => db.Ejercicios.ToListAsync());
        ejercicios.Should().Contain(x => x.Nombre == "Global" && x.Origen == OrigenEjercicio.Global && x.CreadoPorId == e.PropietarioId);
        var propio = ejercicios.Single(x => x.Nombre == "Propio de A");
        propio.Should().BeEquivalentTo(new
        {
            Origen = OrigenEjercicio.Propio, CreadoPorId = (Guid?)profeA, NombreEs = "Propio de A", GrupoMuscularEs = "Espalda",
            MusculosSecundarios = "Bíceps,Hombros", InstruccionesEs = "Paso 1\nPaso 2", Fuente = "formio", IdExterno = propio.Id.ToString("N")
        });

        async Task<List<string>> Visibles(Guid usuario, params RolUsuario[] roles)
        {
            List<string> nombres = [];
            await e.Como(usuario, roles).Ejecutar(async sp =>
            {
                var consulta = await sp.GetRequiredService<ServicioVisibilidad>().EjerciciosVisiblesAsync(CancellationToken.None);
                nombres = await consulta.Select(x => x.Nombre).OrderBy(x => x).ToListAsync();
            });
            return nombres;
        }

        (await Visibles(profeA, RolUsuario.Profe)).Should().Equal("Global", "Propio de A");
        (await Visibles(alumnoA, RolUsuario.Alumno)).Should().Equal("Global", "Propio de A");
        (await Visibles(profeB, RolUsuario.Profe)).Should().Equal("Global");
        (await Visibles(alumnoB, RolUsuario.Alumno)).Should().Equal("Global");
        (await Visibles(e.PropietarioId, RolUsuario.Admin)).Should().Equal("Global", "Propio de A");
    }

    [Fact]
    public async Task El_profe_edita_solo_lo_suyo()
    {
        await using var e = await new Entorno().ConPropietario();
        var profeA = await e.CrearUsuario("a@formio.test", RolUsuario.Profe);
        var profeB = await e.CrearUsuario("b@formio.test", RolUsuario.Profe);
        await e.Como(profeA, RolUsuario.Profe).Enviar(Alta("Propio de A"));
        await e.ComoPropietario().Enviar(Alta("Global"));
        var propio = await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Nombre == "Propio de A"));
        var global = await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Nombre == "Global"));
        var catalogo = await CatalogoAsync(e);
        EditarEjercicioComando Editar(Guid id) => new(id, "Nuevo", null, [], null, null);

        (await e.Como(profeB, RolUsuario.Profe).Enviar(Editar(propio.Id))).Error.Codigo.Should().Be(CodigosError.EjercicioNoEncontrado);
        (await e.Como(profeB, RolUsuario.Profe).Enviar(Editar(global.Id))).Error.Codigo.Should().Be(CodigosError.SinPermiso);
        (await e.Como(profeA, RolUsuario.Profe).Enviar(Editar(catalogo))).Error.Codigo.Should().Be(CodigosError.SinPermiso);
        await e.Como(profeA, RolUsuario.Profe).Enviar(Editar(propio.Id));
        (await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Id == propio.Id))).Nombre.Should().Be("Nuevo");
    }

    [Fact]
    public async Task El_admin_corrige_los_textos_del_catalogo_y_la_importacion_no_los_pisa()
    {
        await using var e = await new Entorno().ConPropietario();
        var id = await CatalogoAsync(e);

        await e.Enviar(new EditarEjercicioComando(id, "Plancha frontal", "Core", ["Lumbares"], "Sin equipo", "Apoyá antebrazos."));

        var corregido = await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Id == id));
        corregido.Should().BeEquivalentTo(new
        {
            Nombre = "Plank", NombreEs = "Plancha frontal", GrupoMuscularEs = "Core", EquipamientoEs = "Sin equipo",
            InstruccionesEs = "Apoyá antebrazos.", Corregido = true, Origen = OrigenEjercicio.Catalogo
        });

        corregido.Actualizar(new DatosEjercicio("free-exercise-db", "Plank", "Plank", "abdominals", "Abdominales", null, "body only",
            "Peso corporal", "beginner", "strength", null, "Hold it longer."), e.Reloj.UtcAhora);
        corregido.Traducir("Plancha", "Otra traducción");
        corregido.Should().BeEquivalentTo(new
        {
            NombreEs = "Plancha frontal", GrupoMuscularEs = "Core", EquipamientoEs = "Sin equipo", InstruccionesEs = "Apoyá antebrazos.",
            Instrucciones = "Hold it longer."
        });
    }

    [Fact]
    public async Task Las_imagenes_se_validan_achican_y_guardan_con_clave_nueva()
    {
        await using var e = await new Entorno().ConPropietario();
        e.Almacen.EstaConfigurado.Returns(true);
        e.Lectura.PrimeroAsync<EjercicioFila>(Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(new EjercicioFila { Id = Guid.NewGuid(), Nombre = "x" });
        await e.Enviar(Alta());
        var id = (await e.Leer(db => db.Ejercicios.SingleAsync())).Id;
        var catalogo = await CatalogoAsync(e);

        var png = Imagen(1600, 400, SKEncodedImageFormat.Png);
        (await e.Enviar(new SubirImagenEjercicioComando(id, 1, new MemoryStream(png), png.Length))).EsExitoso.Should().BeTrue();
        await e.Almacen.Received(1).SubirAsync(Arg.Is<string>(k => k.StartsWith($"formio/{id:N}/1-") && k.EndsWith(".jpg")),
            Arg.Any<Stream>(), "image/jpeg", Arg.Any<CancellationToken>());
        var clave = (await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Id == id))).Imagen1Key;

        await e.Enviar(new SubirImagenEjercicioComando(id, 1, new MemoryStream(png), png.Length));
        (await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Id == id))).Imagen1Key.Should().NotBe(clave);

        var texto = "no soy una imagen"u8.ToArray();
        (await e.Enviar(new SubirImagenEjercicioComando(id, 2, new MemoryStream(texto), texto.Length))).Error.Codigo.Should().Be(CodigosError.ImagenInvalida);
        (await e.Enviar(new SubirImagenEjercicioComando(id, 2, new MemoryStream(png), 3 * 1024 * 1024))).Error.Codigo.Should().Be(CodigosError.ImagenInvalida);
        (await e.Enviar(new SubirImagenEjercicioComando(id, 3, new MemoryStream(png), png.Length))).Error.Codigo.Should().Be(CodigosError.ImagenInvalida);
        (await e.Enviar(new SubirImagenEjercicioComando(catalogo, 1, new MemoryStream(png), png.Length))).Error.Codigo.Should().Be(CodigosError.SinPermiso);

        await e.Enviar(new QuitarImagenEjercicioComando(id, 1));
        (await e.Leer(db => db.Ejercicios.SingleAsync(x => x.Id == id))).Imagen1Key.Should().BeNull();
    }

    [Theory]
    [InlineData(1600, 400, SKEncodedImageFormat.Png, 800, 200)]
    [InlineData(300, 900, SKEncodedImageFormat.Webp, 267, 800)]
    [InlineData(640, 480, SKEncodedImageFormat.Jpeg, 640, 480)]
    public void El_procesador_achica_a_800_px_sin_agrandar_y_devuelve_jpeg(int ancho, int alto, SKEncodedImageFormat formato, int anchoEsperado, int altoEsperado)
    {
        var salida = ProcesadorImagenes.Normalizar(Imagen(ancho, alto, formato));

        salida.Should().NotBeNull();
        using var codec = SKCodec.Create(SKData.CreateCopy(salida));
        codec.EncodedFormat.Should().Be(SKEncodedImageFormat.Jpeg);
        (codec.Info.Width, codec.Info.Height).Should().Be((anchoEsperado, altoEsperado));
    }

    [Fact]
    public void El_procesador_rechaza_lo_que_no_es_jpg_png_o_webp()
    {
        ProcesadorImagenes.Normalizar("GIF89a"u8.ToArray()).Should().BeNull();
        ProcesadorImagenes.Normalizar(Imagen(10, 10, SKEncodedImageFormat.Png)[..20]).Should().BeNull();
    }

    private static byte[] Imagen(int ancho, int alto, SKEncodedImageFormat formato)
    {
        using var bitmap = new SKBitmap(ancho, alto);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.IndianRed);
        }

        using var imagen = SKImage.FromBitmap(bitmap);
        using var datos = imagen.Encode(formato, 90);
        return datos.ToArray();
    }
}
