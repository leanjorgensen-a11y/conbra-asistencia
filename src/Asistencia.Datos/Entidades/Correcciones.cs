namespace Asistencia.Datos.Entidades;

public static class TipoAjuste
{
    /// <summary>Agrega una fichada que el reloj no registro (olvido, reloj caido, etc.).</summary>
    public const string Alta = "ALTA";
    /// <summary>Deja sin efecto una fichada existente (duplicada, erronea). La original no se borra.</summary>
    public const string Baja = "BAJA";
}

public static class OrigenFichada
{
    public const string Reloj = "RELOJ";
    public const string Cronos = "CRONOS";
    public const string Ajuste = "AJUSTE";
}

/// <summary>
/// Correccion manual de fichadas. Las fichadas originales nunca se modifican: corregir una hora
/// es una BAJA de la fichada equivocada mas un ALTA con la hora correcta, ambas con motivo.
/// Un ajuste no se borra: se anula, y queda registrado quien y por que.
/// </summary>
public class FichadaAjuste
{
    public long Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public required string Tipo { get; set; }
    /// <summary>ALTA: hora de la fichada que se agrega.</summary>
    public DateTime? FechaHora { get; set; }
    /// <summary>BAJA: fichada que se deja sin efecto (RELOJ = fichadas_originales.id, CRONOS = fichadas_cronos.cronos_id, AJUSTE = otro alta).</summary>
    public string? Origen { get; set; }
    public long? OrigenId { get; set; }
    public required string Motivo { get; set; }
    public required string Usuario { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? AnuladoEn { get; set; }
    public string? AnuladoPor { get; set; }
    public string? AnuladoMotivo { get; set; }
}

/// <summary>
/// Novedad por intervalo dentro de un dia: salida al medico, tramite personal, etc.
/// Se registra por horario (desde/hasta) y no por fichada, para que siga valida aunque
/// las fichadas de ese dia se corrijan.
/// </summary>
public class NovedadHoraria
{
    public long Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    public int JustificacionId { get; set; }
    public Justificacion? Justificacion { get; set; }
    public string? Observacion { get; set; }
    public required string Usuario { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? AnuladaEn { get; set; }
    public string? AnuladaPor { get; set; }
}

/// <summary>
/// Vista v_fichadas_efectivas: las fichadas que valen para el calculo.
/// Fichadas unificadas (reloj + historial de Cronos) sin las dadas de baja, mas las altas manuales.
/// </summary>
public class FichadaEfectiva
{
    public required string Origen { get; set; }
    public long OrigenId { get; set; }
    public int? RelojId { get; set; }
    public int EmpleadoId { get; set; }
    public DateTime FechaHora { get; set; }
    public int? Evento { get; set; }
}
