using Formio.Application.Comunes;
using Formio.Application.Comunes.Interfaces;
using Formio.Application.Funcionalidades.Auth;
using Formio.Application.Funcionalidades.Balanza;
using Formio.Application.Funcionalidades.Comidas;
using Formio.Application.Funcionalidades.Recordatorios;
using Formio.Application.Funcionalidades.Usuarios;
using Formio.Domain.Comunes;
using Formio.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Formio.Application.UnitTests;

public sealed class UsuariosTests
{
    [Fact]
    public void La_contrasena_temporal_tiene_12_caracteres_sin_ambiguos()
    {
        for (var i = 0; i < 200; i++)
        {
            var temporal = Passwords.GenerarTemporal();
            temporal.Should().HaveLength(12).And.MatchRegex("[a-z]").And.MatchRegex("[A-Z]").And.MatchRegex("[0-9]");
            temporal.Should().NotContainAny("0", "O", "o", "1", "l", "I", "i");
        }
    }

    [Fact]
    public async Task El_admin_crea_un_profe_con_temporal_que_obliga_a_cambiarla()
    {
        await using var e = await new Entorno().ConPropietario();

        var alta = (await e.Enviar(new CrearProfeComando("Ana", "Pérez", " Ana@Formio.test ", "+54 351 555-1234"))).Valor();

        alta.Usuario.Should().BeEquivalentTo(new
        {
            Nombre = "Ana", Apellido = "Pérez", Email = "ana@formio.test", Roles = new[] { RolUsuario.Profe },
            DebeCambiarPassword = true, Activo = true, CantidadAlumnos = 0
        });
        alta.Usuario.CreadoPor!.Id.Should().Be(e.PropietarioId);
        alta.PasswordTemporal.Should().HaveLength(12);

        var login = (await e.SinUsuario().Enviar(new LoginComando("ana@formio.test", alta.PasswordTemporal))).Valor();
        login.DebeCambiarPassword.Should().BeTrue();
        login.Roles.Should().Equal(RolUsuario.Profe);
        (await e.Enviar(new CrearProfeComando("Otra", "Vez", "otra@formio.test", null))).Error.Codigo.Should().Be(CodigosError.SinPermiso);
    }

    [Fact]
    public async Task El_email_es_unico()
    {
        await using var e = await new Entorno().ConPropietario();
        var profe = (await e.Enviar(new CrearProfeComando("Ana", "Pérez", "ana@formio.test", null))).Valor().Usuario.Id;
        await e.Guardar(db => db.Usuarios.Single(u => u.Id == profe).ActualizarPassword("hash:x"));

        (await e.Enviar(new CrearProfeComando("Ana", "Otra", "ANA@formio.test", null))).Error.Codigo.Should().Be(CodigosError.EmailEnUso);
        (await e.Enviar(new CrearAlumnoComando("Ana", "Otra", Entorno.Email, null, profe, null, null))).Error.Codigo
            .Should().Be(CodigosError.EmailEnUso);
    }

    [Fact]
    public async Task El_profe_crea_alumnos_a_su_cargo_y_el_admin_tiene_que_elegir_profe()
    {
        await using var e = await new Entorno().ConPropietario();
        var profe = await e.CrearUsuario("profe@formio.test", RolUsuario.Profe);

        (await e.Enviar(new CrearAlumnoComando("Juan", "Gómez", "juan@formio.test", null, null, null, null))).Error.Codigo
            .Should().Be(CodigosError.ProfeInvalido);
        var delAdmin = (await e.Enviar(new CrearAlumnoComando("Juan", "Gómez", "juan@formio.test", null, profe, null, null))).Valor();
        delAdmin.Usuario.Profe!.Id.Should().Be(profe);

        var delProfe = (await e.Como(profe, RolUsuario.Profe)
            .Enviar(new CrearAlumnoComando("Eva", "Sosa", "eva@formio.test", null, Guid.NewGuid(), null, null))).Valor();
        delProfe.Usuario.Profe!.Id.Should().Be(profe, "el profe que crea queda a cargo aunque mande otro");
        delProfe.Usuario.Roles.Should().Equal(RolUsuario.Alumno);
        (await e.Leer(db => db.Perfiles.AnyAsync(p => p.UsuarioId == delProfe.Usuario.Id))).Should().BeTrue();

        var lista = (await e.Enviar(new ListarUsuariosConsulta())).Valor();
        lista.Items.Select(u => u.Email).Should().BeEquivalentTo("juan@formio.test", "eva@formio.test");
    }

    [Fact]
    public async Task El_profe_no_gestiona_alumnos_ajenos()
    {
        await using var e = await new Entorno().ConPropietario();
        var profeA = await e.CrearUsuario("a@formio.test", RolUsuario.Profe);
        var profeB = await e.CrearUsuario("b@formio.test", RolUsuario.Profe);
        var alumnoB = await e.CrearUsuario("alumno@formio.test", RolUsuario.Alumno, profeB);
        e.Como(profeA, RolUsuario.Profe);

        (await e.Enviar(new ObtenerUsuarioConsulta(alumnoB))).Error.Codigo.Should().Be(CodigosError.UsuarioNoEncontrado);
        (await e.Enviar(new ResetearPasswordComando(alumnoB))).Error.Tipo.Should().Be(TipoError.NoEncontrado);
        (await e.Enviar(new CambiarEstadoUsuarioComando(alumnoB, false))).Error.Tipo.Should().Be(TipoError.NoEncontrado);
        (await e.Enviar(new ListarUsuariosConsulta(RolUsuario.Profe))).Error.Codigo.Should().Be(CodigosError.SinPermiso);
        (await e.Enviar(new ReasignarProfeComando(alumnoB, profeA))).Error.Codigo.Should().Be(CodigosError.SinPermiso);
    }

    [Fact]
    public async Task Desactivar_revoca_las_sesiones_y_bloquea_el_login()
    {
        await using var e = await new Entorno().ConPropietario();
        var profe = await e.CrearUsuario("profe@formio.test", RolUsuario.Profe);
        var alumno = await e.CrearUsuario("alumno@formio.test", RolUsuario.Alumno, profe);
        var login = (await e.SinUsuario().Enviar(new LoginComando("alumno@formio.test", Entorno.Password))).Valor();

        (await e.Como(profe, RolUsuario.Profe).Enviar(new CambiarEstadoUsuarioComando(alumno, false))).Valor().Activo.Should().BeFalse();

        (await e.SinUsuario().Enviar(new RefrescarComando(login.RefreshToken))).EsFallido.Should().BeTrue();
        (await e.Enviar(new LoginComando("alumno@formio.test", Entorno.Password))).Error.Codigo.Should().Be(CodigosError.UsuarioDesactivado);

        (await e.Como(profe, RolUsuario.Profe).Enviar(new CambiarEstadoUsuarioComando(alumno, true))).Valor().Activo.Should().BeTrue();
        (await e.SinUsuario().Enviar(new LoginComando("alumno@formio.test", Entorno.Password))).EsExitoso.Should().BeTrue();
    }

    [Fact]
    public async Task El_dueno_y_uno_mismo_estan_protegidos()
    {
        await using var e = await new Entorno().ConPropietario();
        var otroAdmin = await e.CrearUsuario("admin2@formio.test", RolUsuario.Admin);

        (await e.Enviar(new CambiarEstadoUsuarioComando(e.PropietarioId, false))).Error.Codigo.Should().Be(CodigosError.UsuarioProtegido);
        (await e.Como(otroAdmin, RolUsuario.Admin).Enviar(new CambiarEstadoUsuarioComando(e.PropietarioId, false))).Error.Codigo
            .Should().Be(CodigosError.UsuarioProtegido);
        (await e.Enviar(new ResetearPasswordComando(e.PropietarioId))).Error.Codigo.Should().Be(CodigosError.UsuarioProtegido);
        (await e.Enviar(new ActualizarUsuarioComando(e.PropietarioId, "Yo", "Dueño", "otro@formio.test", null))).Error.Codigo
            .Should().Be(CodigosError.UsuarioProtegido);
        (await e.Enviar(new ActualizarUsuarioComando(e.PropietarioId, "Yo", "Dueño", Entorno.Email, null))).Valor().Nombre.Should().Be("Yo");
    }

    [Fact]
    public async Task Resetear_genera_otra_temporal_y_cierra_las_sesiones()
    {
        await using var e = await new Entorno().ConPropietario();
        var profe = await e.CrearUsuario("profe@formio.test", RolUsuario.Profe);
        var alumno = await e.CrearUsuario("alumno@formio.test", RolUsuario.Alumno, profe);
        var login = (await e.SinUsuario().Enviar(new LoginComando("alumno@formio.test", Entorno.Password))).Valor();

        var temporal = (await e.ComoPropietario().Enviar(new ResetearPasswordComando(alumno))).Valor().PasswordTemporal;

        (await e.SinUsuario().Enviar(new RefrescarComando(login.RefreshToken))).EsFallido.Should().BeTrue();
        (await e.Enviar(new LoginComando("alumno@formio.test", Entorno.Password))).EsFallido.Should().BeTrue();
        var nuevo = (await e.Enviar(new LoginComando("alumno@formio.test", temporal))).Valor();
        nuevo.DebeCambiarPassword.Should().BeTrue();

        var cambio = await e.Como(alumno, RolUsuario.Alumno).Enviar(new CambiarPasswordComando(temporal, "nueva-clave-1"));
        cambio.Valor().DebeCambiarPassword.Should().BeFalse();
        (await e.SinUsuario().Enviar(new RefrescarComando(nuevo.RefreshToken))).EsFallido.Should().BeTrue("cambiarla revoca las demás sesiones");
    }

    [Theory]
    [InlineData("corta1", "al menos 8")]
    [InlineData("sololetras", "un número")]
    [InlineData("12345678", "una letra")]
    public async Task La_contrasena_nueva_cumple_las_reglas(string nueva, string mensaje)
    {
        await using var e = await new Entorno().ConPropietario();

        var resultado = await e.Enviar(new CambiarPasswordComando(Entorno.Password, nueva));

        resultado.Error.Tipo.Should().Be(TipoError.Validacion);
        resultado.Error.Detalles.Should().Contain(d => d.Mensaje.Contains(mensaje));
    }

    [Fact]
    public async Task Cambiar_la_contrasena_pide_la_actual()
    {
        await using var e = await new Entorno().ConPropietario();

        (await e.Enviar(new CambiarPasswordComando("otra-clave-1", "nueva-clave-1"))).Error.Codigo.Should().Be(CodigosError.PasswordIncorrecta);
    }

    [Fact]
    public async Task Cinco_fallos_bloquean_el_email_por_15_minutos()
    {
        await using var e = await new Entorno().ConPropietario();
        e.SinUsuario();
        for (var i = 0; i < 5; i++)
        {
            (await e.Enviar(new LoginComando(Entorno.Email, "mal-" + i))).Error.Codigo.Should().Be(CodigosError.CredencialesInvalidas);
        }

        (await e.Enviar(new LoginComando(Entorno.Email, Entorno.Password))).Error.Should()
            .Match<Error>(x => x.Tipo == TipoError.DemasiadasSolicitudes && x.Codigo == CodigosError.DemasiadosIntentos);

        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(16);
        (await e.Enviar(new LoginComando(Entorno.Email, Entorno.Password))).EsExitoso.Should().BeTrue();
    }

    [Fact]
    public async Task El_admin_reasigna_un_alumno_a_otro_profe_activo()
    {
        await using var e = await new Entorno().ConPropietario();
        var profeA = await e.CrearUsuario("a@formio.test", RolUsuario.Profe);
        var profeB = await e.CrearUsuario("b@formio.test", RolUsuario.Profe);
        var alumno = await e.CrearUsuario("alumno@formio.test", RolUsuario.Alumno, profeA);

        (await e.Enviar(new ReasignarProfeComando(alumno, profeB))).Valor().Profe!.Id.Should().Be(profeB);
        (await e.Enviar(new ReasignarProfeComando(alumno, alumno))).Error.Codigo.Should().Be(CodigosError.ProfeInvalido);
        (await e.Como(profeA, RolUsuario.Profe).Enviar(new ObtenerUsuarioConsulta(alumno))).EsFallido.Should().BeTrue();
    }
}

public sealed class AislamientoTests
{
    [Fact]
    public async Task Los_datos_del_dueno_siguen_siendo_suyos_y_otro_alumno_no_los_ve()
    {
        await using var e = await new Entorno().ConPropietario();
        var pesaje = (await e.Enviar(new RegistrarPesoComando(null, 101m, null))).Valor();
        var comida = (await e.Enviar(new CrearComidaComando(null, TipoComida.Desayuno, null, null,
            [new ItemInput(null, "Yogur", 200, 120, 8, 14, 3)]))).Valor();
        (await e.Leer(db => db.Pesajes.SingleAsync())).UsuarioId.Should().Be(e.PropietarioId);

        var otro = await e.CrearUsuario("otro@formio.test", RolUsuario.Alumno, await e.CrearUsuario("p@formio.test", RolUsuario.Profe));
        e.Como(otro, RolUsuario.Alumno);

        (await e.Enviar(new ModificarPesoComando(pesaje.Id, null, 99m, null))).Error.Codigo.Should().Be(CodigosError.PesajeNoEncontrado);
        (await e.Enviar(new EliminarPesoComando(pesaje.Id))).Error.Codigo.Should().Be(CodigosError.PesajeNoEncontrado);
        (await e.Enviar(new EliminarComidaComando(comida.Id))).Error.Codigo.Should().Be(CodigosError.ComidaNoEncontrada);

        var propio = (await e.Enviar(new RegistrarPesoComando(null, 80m, null))).Valor();
        (await e.Leer(db => db.Pesajes.SingleAsync(p => p.Id == propio.Id))).UsuarioId.Should().Be(otro);

        e.ComoPropietario();
        (await e.Enviar(new ModificarPesoComando(pesaje.Id, null, 100.5m, null))).Valor().PesoKg.Should().Be(100.5m);
        (await e.Leer(db => db.Pesajes.SingleAsync(p => p.Id == pesaje.Id))).PesoKg.Should().Be(100.5m);
    }

    [Fact]
    public async Task Guardar_una_entidad_de_usuario_sin_usuario_actual_falla()
    {
        await using var e = await new Entorno().ConPropietario();
        e.SinUsuario();

        var guardar = () => e.Enviar(new RegistrarPesoComando(null, 101m, null));

        await guardar.Should().ThrowAsync<InvalidOperationException>();
    }
}

public sealed class RecordatoriosPorUsuarioTests
{
    [Fact]
    public async Task El_job_crea_los_del_dia_una_vez_y_notifica_los_vencidos_sin_duplicar()
    {
        await using var e = await new Entorno().ConPropietario();
        var otro = await e.CrearUsuario("otro@formio.test", RolUsuario.Alumno, await e.CrearUsuario("p@formio.test", RolUsuario.Profe));
        e.Reloj.Ahora = Entorno.Lunes.Date.AddHours(0).AddMinutes(5);

        (await e.Enviar(new ProcesarRecordatoriosUsuarioComando())).Valor().Should().Be(0);
        var creados = await e.Leer(db => db.Recordatorios.Where(r => r.UsuarioId == e.PropietarioId).CountAsync());
        creados.Should().BeGreaterThan(0);
        (await e.Leer(db => db.Recordatorios.AnyAsync(r => r.UsuarioId == otro))).Should().BeFalse();

        e.Reloj.Ahora = Entorno.Lunes.Date.AddHours(23).AddMinutes(55);
        var notificados = (await e.Enviar(new ProcesarRecordatoriosUsuarioComando())).Valor();
        notificados.Should().BeGreaterThan(0);
        (await e.Enviar(new ProcesarRecordatoriosUsuarioComando())).Valor().Should().Be(0, "correrlo de nuevo no duplica");
        (await e.Leer(db => db.Recordatorios.CountAsync(r => r.UsuarioId == e.PropietarioId))).Should().Be(creados);
        (await e.Leer(db => db.Notificaciones.CountAsync(n => n.UsuarioId == e.PropietarioId && n.Tipo == TipoNotificacion.Recordatorio)))
            .Should().Be(notificados);
    }
}

public sealed class LimiteCoachTests
{
    [Fact]
    public async Task El_alumno_tiene_un_limite_de_mensajes_por_dia_y_el_admin_no()
    {
        await using var e = await new Entorno().ConPropietario();
        e.Ia.EstaConfigurado.Returns(true);
        e.Ia.ConversarAsync(default!, default).ReturnsForAnyArgs(Result.Exito(new RespuestaCoachIa("Dale.", null)));
        var alumno = await e.CrearUsuario("alumno@formio.test", RolUsuario.Alumno);

        e.Como(alumno, RolUsuario.Alumno);
        for (var i = 0; i < Funcionalidades.Coach.OpcionesCoach.LimitePorDefecto; i++)
        {
            (await e.Enviar(new Funcionalidades.Coach.EnviarMensajeCoachComando(null, $"Pregunta {i}"))).EsExitoso.Should().BeTrue();
        }

        var limite = await e.Enviar(new Funcionalidades.Coach.EnviarMensajeCoachComando(null, "Una más"));
        limite.Error.Codigo.Should().Be(CodigosError.LimiteCoach);
        limite.Error.Tipo.Should().Be(TipoError.DemasiadasSolicitudes);
        e.Ia.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IClienteIa.ConversarAsync))
            .Should().Be(Funcionalidades.Coach.OpcionesCoach.LimitePorDefecto, "pasado el límite no se llama a la IA");

        e.ComoPropietario();
        (await e.Enviar(new Funcionalidades.Coach.EnviarMensajeCoachComando(null, "El admin no tiene límite"))).EsExitoso.Should().BeTrue();

        e.Reloj.Ahora = e.Reloj.Ahora.AddDays(1).Date.AddHours(0.1);
        e.Como(alumno, RolUsuario.Alumno);
        (await e.Enviar(new Funcionalidades.Coach.EnviarMensajeCoachComando(null, "Al otro día"))).EsExitoso.Should().BeTrue();
    }
}
