namespace Asistencia.Datos.Entidades;

/// <summary>Valor de configuracion del sistema, editable desde el panel (Configuracion).</summary>
public class Parametro
{
    public required string Clave { get; set; }
    public string? Valor { get; set; }
    public DateTime ActualizadoEn { get; set; }
    public string? ActualizadoPor { get; set; }
}
