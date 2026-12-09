namespace Asistencia.Datos.Entidades;

/// <summary>
/// Un registro de auditoria: quien hizo que y cuando desde el panel. Los cambios de datos los arma solo
/// un interceptor (altas, modificaciones y bajas); los ingresos, salidas y cambios de clave se registran a mano.
/// Solo inserción, salvo la purga por fechas que hace un Administrador.
/// </summary>
public class RegistroAuditoria
{
    public long Id { get; set; }
    public DateTime Fecha { get; set; }
    public required string Usuario { get; set; }
    public string? Ip { get; set; }
    /// <summary>Ver <see cref="AccionesAuditoria"/>.</summary>
    public required string Accion { get; set; }
    /// <summary>Tabla afectada (empleados, novedades...). Null en los eventos de sesion.</summary>
    public string? Tabla { get; set; }
    public string? RegistroId { get; set; }
    /// <summary>Texto para reconocer el registro (nombre del empleado, del usuario...) o detalle del evento.</summary>
    public string? Descripcion { get; set; }
    /// <summary>JSON: en altas y bajas {campo: valor}; en modificaciones {campo: {antes, despues}}.</summary>
    public string? Cambios { get; set; }
}

public static class AccionesAuditoria
{
    public const string Alta = "Alta";
    public const string Modificacion = "Modificación";
    public const string Baja = "Baja";
    public const string Ingreso = "Ingreso";
    public const string IngresoFallido = "Ingreso fallido";
    public const string Salida = "Salida";
    public const string Clave = "Clave";
    public const string Purga = "Purga";

    public static readonly string[] Todas = [Alta, Modificacion, Baja, Ingreso, IngresoFallido, Salida, Clave, Purga];
}
