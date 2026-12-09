namespace Asistencia.Datos.Entidades;

/// <summary>Dias de vacaciones que le corresponden a una persona en un año (acreditados el 1/10).</summary>
public class VacacionSaldo
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int Anio { get; set; }
    /// <summary>Derecho calculado: por tramo de antiguedad o prorrateo del primer año.</summary>
    public int DiasGenerados { get; set; }
    public int AntiguedadAnios { get; set; }
    public required string TipoCalculo { get; set; }
    public DateOnly FechaAcreditacion { get; set; }
    public DateTime CalculadoEn { get; set; }
    /// <summary>Ajuste (auditado) del saldo real: si esta cargado reemplaza a DiasGenerados. Ej.: lo tomado antes del sistema.</summary>
    public int? DiasAjustado { get; set; }
    public DateTime? AjustadoEn { get; set; }
    public string? AjustadoPor { get; set; }
    public int Base => DiasAjustado ?? DiasGenerados;
}

public static class TipoPeriodoVacaciones
{
    public const string Toma = "Toma";
    /// <summary>Saldo pendiente liquidado al darse de baja (sin fechas).</summary>
    public const string Liquidacion = "Liquidacion";
    /// <summary>Dias no gozados que la persona prefiere cobrar: se descuentan del saldo por cantidad, sin fechas ni novedad en el fichero.</summary>
    public const string Cobro = "Cobro";
    /// <summary>Dias que la persona entrega para compensar horas adeudadas: igual que el cobro, sin fechas ni novedad en el fichero.</summary>
    public const string Compensacion = "Compensacion";
}

/// <summary>Una toma de vacaciones (o la liquidacion por baja), con su recibo y la novedad que genera en el fichero.</summary>
public class VacacionPeriodo
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public required string Tipo { get; set; }
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    public int DiasHabiles { get; set; }
    public string? Observacion { get; set; }
    /// <summary>Numero de recibo correlativo (CEN-AAAA-NNNNNN, como en Bragatex).</summary>
    public string? NumeroRecibo { get; set; }
    /// <summary>Novedad "Vacaciones" que la toma crea en el fichero (se anula con la toma).</summary>
    public int? NovedadId { get; set; }
    public Novedad? Novedad { get; set; }
    public string? CargadoPor { get; set; }
    public DateTime CargadoEn { get; set; }
    public string? ModificadoPor { get; set; }
    public DateTime? ModificadoEn { get; set; }
    public DateTime? AnuladoEn { get; set; }
    public string? AnuladoPor { get; set; }
    /// <summary>IdPeriodo en Bragatex RRHH si se importo de ahi.</summary>
    public long? OrigenBragatexId { get; set; }
    public List<VacacionImputacion> Imputaciones { get; set; } = [];
}

/// <summary>Cuantos dias de cada año descuenta un periodo (el año mas viejo primero).</summary>
public class VacacionImputacion
{
    public int Id { get; set; }
    public int PeriodoId { get; set; }
    public VacacionPeriodo? Periodo { get; set; }
    public int Anio { get; set; }
    public int Dias { get; set; }
}

/// <summary>Recibo firmado por el empleado (escaneado), aparte para no cargarlo con cada periodo.</summary>
public class VacacionRecibo
{
    public int PeriodoId { get; set; }
    public VacacionPeriodo? Periodo { get; set; }
    public required string Nombre { get; set; }
    public required string TipoContenido { get; set; }
    public required byte[] Contenido { get; set; }
    public string? SubidoPor { get; set; }
    public DateTime SubidoEn { get; set; }
}
