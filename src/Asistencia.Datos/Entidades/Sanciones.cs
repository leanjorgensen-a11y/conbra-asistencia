namespace Asistencia.Datos.Entidades;

public static class TipoSancion
{
    public const string LlamadoAtencion = "llamado";
    public const string Apercibimiento = "apercibimiento";
    public const string Suspension = "suspension";
    public static readonly Dictionary<string, string> Nombres = new()
    {
        [LlamadoAtencion] = "Llamado de atención", [Apercibimiento] = "Apercibimiento", [Suspension] = "Suspensión",
    };
}

/// <summary>
/// Sancion disciplinaria: llamado de atencion, apercibimiento o suspension, con el texto completo que se le entrega a la
/// persona y el documento firmado. Si lleva dias, crea la novedad "SUSPENSION" en el fichero desde el dia indicado
/// (esos dias no figuran como ausencia). Anular deja el registro y anula la novedad.
/// </summary>
public class Sancion
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public required string Tipo { get; set; }
    /// <summary>Dia en que se aplica (se notifica).</summary>
    public DateOnly Fecha { get; set; }
    /// <summary>Motivo corto, para las listas.</summary>
    public required string Motivo { get; set; }
    /// <summary>Texto completo de la sancion (se pega del modelo) y se imprime para la firma.</summary>
    public string? Texto { get; set; }
    /// <summary>Dias de suspension (0 = sin dias).</summary>
    public int Dias { get; set; }
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    /// <summary>La novedad que cubre los dias en el fichero.</summary>
    public int? NovedadId { get; set; }
    public Novedad? Novedad { get; set; }
    public string? CargadoPor { get; set; }
    public DateTime CargadoEn { get; set; }
    public string? ModificadoPor { get; set; }
    public DateTime? ModificadoEn { get; set; }
    public DateTime? AnuladaEn { get; set; }
    public string? AnuladaPor { get; set; }
    public string? AnuladaMotivo { get; set; }
    public SancionDocumento? Documento { get; set; }
}

/// <summary>El documento firmado por la persona (foto o PDF), guardado en la base: entra en el respaldo.</summary>
public class SancionDocumento
{
    public int Id { get; set; }
    public int SancionId { get; set; }
    public required string Nombre { get; set; }
    public required string TipoContenido { get; set; }
    public required byte[] Contenido { get; set; }
    public int Tamano { get; set; }
    public string? SubidoPor { get; set; }
    public DateTime SubidoEn { get; set; }
}
