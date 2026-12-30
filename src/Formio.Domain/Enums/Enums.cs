namespace Formio.Domain.Enums;

public enum Sexo
{
    Masculino = 1,
    Femenino = 2
}

public enum NivelActividad
{
    Sedentario = 1,
    Ligero = 2,
    Moderado = 3,
    Activo = 4,
    MuyActivo = 5
}

public enum TipoComida
{
    Desayuno = 1,
    Almuerzo = 2,
    Merienda = 3,
    Cena = 4,
    Colacion = 5
}

public enum OrigenItem
{
    Catalogo = 1,
    Ia = 2,
    Manual = 3
}

public enum TipoEjercicioPlan
{
    Fuerza = 1,
    Core = 2,
    Cardio = 3
}

public enum EstadoSesion
{
    EnCurso = 1,
    Completada = 2,
    Cancelada = 3
}

public enum TipoDia
{
    Descanso = 0,
    Fuerza = 1,
    Cardio = 2
}

public enum FasePlan
{
    Tecnica = 1,
    Progresion = 2,
    Consolidacion = 3
}

public enum TipoRecordatorio
{
    Peso = 1,
    Gym = 2,
    Comidas = 3,
    Cinta = 4,
    CintaSeguimiento = 5
}

public enum EstadoRecordatorio
{
    Pendiente = 1,
    Cumplido = 2,
    Notificado = 3
}

public enum TipoNotificacion
{
    Recordatorio = 1,
    Logro = 2,
    Sistema = 3
}

public enum TipoLogro
{
    KgBajado = 1,
    NuevoMinimo = 2
}

public enum OrigenPesoInicial
{
    Manual = 1,
    PrimerPesaje = 2
}

public enum RolMensaje
{
    Usuario = 1,
    Coach = 2
}

public enum TipoRacha
{
    Gym = 1,
    Actividad = 2
}

public enum DiaSemana
{
    Lunes = 1,
    Martes = 2,
    Miercoles = 3,
    Jueves = 4,
    Viernes = 5,
    Sabado = 6,
    Domingo = 7
}

public static class DiaSemanaExtensiones
{
    public static DayOfWeek ADayOfWeek(this DiaSemana dia) => (DayOfWeek)((int)dia % 7);

    public static DiaSemana ADiaSemana(this DayOfWeek dia) => dia == DayOfWeek.Sunday ? DiaSemana.Domingo : (DiaSemana)(int)dia;
}

public enum RolUsuario
{
    Admin = 1,
    Profe = 2,
    Alumno = 3
}

public enum OrigenPlan
{
    Generado = 1,
    Asignado = 2
}

public enum OrigenEjercicio
{
    Catalogo = 1,
    Global = 2,
    Propio = 3
}

public enum ObjetivoPlantilla
{
    BajarDePeso = 1,
    Fuerza = 2,
    General = 3
}

public enum NivelPlantilla
{
    Principiante = 1,
    Intermedio = 2,
    Avanzado = 3
}
