namespace Asistencia.Datos.Entidades;

public static class Frecuencia
{
    public const string Diaria = "DIARIA";
    public const string Semanal = "SEMANAL";
    public const string Mensual = "MENSUAL";
}

/// <summary>Informe que se envia solo por correo con una frecuencia.</summary>
public class InformeProgramado
{
    public int Id { get; set; }
    /// <summary>Clave del informe (ver Informes.Catalogo en el panel).</summary>
    public required string Informe { get; set; }
    public required string Frecuencia { get; set; }
    public TimeOnly Hora { get; set; } = new(7, 0);
    /// <summary>Semanal: 1 = lunes ... 7 = domingo.</summary>
    public int? DiaSemana { get; set; }
    /// <summary>Mensual: dia del mes (1 a 28).</summary>
    public int? DiaMes { get; set; }
    /// <summary>Direcciones separadas por coma o punto y coma.</summary>
    public required string Destinatarios { get; set; }
    public int? SeccionId { get; set; }
    public Seccion? Seccion { get; set; }
    public bool Activo { get; set; } = true;
    public string? CreadoPor { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? UltimoEnvioEn { get; set; }
    public string? UltimoResultado { get; set; }
    public bool UltimoOk { get; set; }

    /// <summary>Proxima vez que corresponde enviarlo, a partir de un momento.</summary>
    public DateTime ProximoEnvio(DateTime desde)
    {
        var dia = desde.Date;
        for (int i = 0; i < 62; i++, dia = dia.AddDays(1))
        {
            var momento = dia + Hora.ToTimeSpan();
            if (momento <= desde) continue;
            bool toca = Frecuencia switch
            {
                Entidades.Frecuencia.Diaria => true,
                Entidades.Frecuencia.Semanal => ((int)dia.DayOfWeek + 6) % 7 + 1 == (DiaSemana ?? 1),
                Entidades.Frecuencia.Mensual => dia.Day == (DiaMes ?? 1),
                _ => false,
            };
            if (toca) return momento;
        }
        return DateTime.MaxValue;
    }
}

public static class OrigenCorreo
{
    public const string Programado = "PROGRAMADO";
    public const string Manual = "MANUAL";
    public const string Prueba = "PRUEBA";
}

/// <summary>Cada correo que salio (o se intento mandar) desde el sistema.</summary>
public class CorreoEnviado
{
    public long Id { get; set; }
    public DateTime EnviadoEn { get; set; }
    public required string Asunto { get; set; }
    public required string Destinatarios { get; set; }
    /// <summary>PROGRAMADO, MANUAL (boton "enviar ahora") o PRUEBA.</summary>
    public required string Origen { get; set; }
    public int? InformeProgramadoId { get; set; }
    public InformeProgramado? InformeProgramado { get; set; }
    public bool Ok { get; set; }
    public string? Resultado { get; set; }
    public string? Usuario { get; set; }
}
