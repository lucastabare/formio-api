namespace Formio.Application.Funcionalidades.Coach;

/// <summary>
/// Límite de mensajes al coach por alumno por día (hora de Córdoba). Config <c>Coach:LimiteDiario</c> o variable
/// <c>COACH_LIMITE_DIARIO</c>; default 30. Los admins no tienen límite.
/// </summary>
public sealed class OpcionesCoach
{
    public const string Seccion = "Coach";
    public const string Variable = "COACH_LIMITE_DIARIO";
    public const int LimitePorDefecto = 30;

    public int LimiteDiario { get; set; } = LimitePorDefecto;
}
