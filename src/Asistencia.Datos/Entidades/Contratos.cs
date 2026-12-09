namespace Asistencia.Datos.Entidades;

public static class ModalidadContrato
{
    public const string Prueba = "prueba";
    public const string Eventual = "eventual";
    public const string PlazoFijo = "plazo_fijo";
    public const string Indeterminado = "indeterminado";
    public static readonly Dictionary<string, string> Nombres = new()
    {
        [Prueba] = "Período de prueba", [Eventual] = "Eventual", [PlazoFijo] = "Plazo fijo", [Indeterminado] = "Tiempo indeterminado",
    };
}

public static class DecisionContrato
{
    public const string Continua = "continua";
    public const string Vence = "vence";
    public const string Renuncia = "renuncia";
    public const string Despido = "despido";
    public const string Anticipado = "anticipado";
    public const string Otras = "otras";
    /// <summary>Las que terminan la relacion: dan la baja en Asis.</summary>
    public static readonly Dictionary<string, string> Bajas = new()
    {
        [Renuncia] = "Renuncia", [Despido] = "Despido", [Anticipado] = "Fin de contrato anticipado", [Otras] = "Otras causales",
    };
    public static readonly Dictionary<string, string> Nombres = new(new Dictionary<string, string>
    {
        [Continua] = "Continúa por tiempo indeterminado", [Vence] = "Se deja vencer",
    }.Concat(Bajas));
}

/// <summary>
/// Contrato de una persona (CCT 130/75): modalidad, vencimiento, la consulta al encargado antes de vencer, la
/// evaluacion de desempeño y la decision al vencimiento. Una persona tiene su historial; el vigente es el ultimo.
/// "Continua por tiempo indeterminado" cierra el contrato y abre uno indeterminado.
/// </summary>
public class Contrato
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public required string Modalidad { get; set; }
    /// <summary>Inicio de este contrato (el primero, el ingreso real).</summary>
    public DateOnly Inicio { get; set; }
    /// <summary>Fin cargado a mano. En periodo de prueba, si esta vacio se calcula con los dias configurados.</summary>
    public DateOnly? Fin { get; set; }
    public string? MotivoEventual { get; set; }
    public string? Decision { get; set; }
    public DateOnly? DecisionFecha { get; set; }
    public string? DecisionPor { get; set; }
    /// <summary>Se consulto al encargado si continua (antes del vencimiento).</summary>
    public bool Consultado { get; set; }
    public string? ConsultadoPor { get; set; }
    public DateTime? ConsultadoEn { get; set; }
    /// <summary>Se le pidio la evaluacion al encargado (todavia no la hizo).</summary>
    public bool EvaluacionConsultada { get; set; }
    public bool Evaluado { get; set; }
    public string? EvaluadoPor { get; set; }
    public DateTime? EvaluadoEn { get; set; }
    public string? Notas { get; set; }
    public string? CreadoPor { get; set; }
    public DateTime CreadoEn { get; set; }
    public string? ModificadoPor { get; set; }
    public DateTime? ModificadoEn { get; set; }
}
