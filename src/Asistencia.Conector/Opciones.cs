namespace Asistencia.Conector;

public sealed class OpcionesConector
{
    /// <summary>Carpeta donde LectorHF19N deja los CSV (subcarpeta salida).</summary>
    public string CarpetaCsv { get; set; } = @"C:\Lector_HF19N\salida";
    /// <summary>Los CSV importados se comprimen en CarpetaCsv\importados y se borran pasado este plazo.</summary>
    public int RetencionDiasArchivo { get; set; } = 90;
    public OpcionesLector Lector { get; set; } = new();
    public OpcionesLectorA300 LectorA300 { get; set; } = new();
    public OpcionesCronos Cronos { get; set; } = new();
}

public sealed class OpcionesLector
{
    /// <summary>
    /// Interruptor general de la descarga directa. Cada reloj se activa y programa por separado
    /// en el panel (Configuracion > Relojes). Si es false, solo se importan los CSV que aparezcan en la carpeta.
    /// </summary>
    public bool Habilitado { get; set; } = true;
    public string Ejecutable { get; set; } = @"C:\Lector_HF19N\LectorHF19N.exe";
    /// <summary>Clave de comunicacion general, para los relojes que no tienen una propia cargada en el panel.</summary>
    public string? Clave { get; set; }
    public int TiempoMaximoSegundos { get; set; } = 300;
    /// <summary>
    /// Horarios en que se ponen en hora los relojes que se desfasaron mas de UmbralDesfaseSegundos (hora del servidor, que
    /// sincroniza por NTP). Lejos de los cambios de turno (6, 14, 22), del mediodia y de la salida de administracion (15).
    /// </summary>
    public string[] HorariosPuestaEnHora { get; set; } = ["03:00", "10:00"];
    public int UmbralDesfaseSegundos { get; set; } = 30;
}

/// <summary>Relojes Anviz A300 de las sucursales (los de CrossChex): ServicioFichadasSucursales.</summary>
public sealed class OpcionesLectorA300
{
    public bool Habilitado { get; set; } = true;
    public string Ejecutable { get; set; } = @"C:\Lector_A300\LectorA300.exe";
    /// <summary>Un reloj con 100.000 registros tarda unos 6 minutos en bajar entero.</summary>
    public int TiempoMaximoSegundos { get; set; } = 900;
    /// <summary>Cuantos relojes se descargan a la vez: cada uno va por su propio enlace de la VPN.</summary>
    public int Simultaneos { get; set; } = 4;
    /// <summary>
    /// Se importa desde estos dias antes de la ultima descarga correcta (el reloj se lee entero igual, pero no se reimporta
    /// toda su memoria cada vez). Cubre un reloj que estuvo con la hora corrida o sin conexion unos dias.
    /// </summary>
    public int DiasSolapamiento { get; set; } = 3;
}

public sealed class OpcionesCronos
{
    public bool Habilitado { get; set; }
    /// <summary>En desuso: lo reemplaza IntervaloMinutos (queda por los appsettings.json ya instalados).</summary>
    public int IntervaloHoras { get; set; } = 6;
    /// <summary>Cada cuanto se sincronizan padron, horarios y novedades (lo que RRHH carga en Cronos se ve enseguida).</summary>
    public int IntervaloMinutos { get; set; } = 30;
    /// <summary>Cada cuanto se traen las fichadas nuevas de Cronos (incremental).</summary>
    public int IntervaloFichadasMinutos { get; set; } = 5;
    /// <summary>
    /// Traer de Cronos padron, horarios, feriados y novedades. En false (cuando RRHH ya carga todo en Asis) Cronos deja
    /// de pisar esos datos y solo se siguen trayendo las fichadas, si Fichadas esta en true.
    /// </summary>
    public bool Padron { get; set; } = true;
    /// <summary>Copiar a Asis las caras, huellas y tarjetas de Cronos (solo las nuevas o cambiadas), en cada sincronizacion.</summary>
    public bool Plantillas { get; set; } = true;
    /// <summary>Traer tambien las fichadas nuevas de Cronos (incremental) en cada sincronizacion.</summary>
    public bool Fichadas { get; set; } = true;
}
