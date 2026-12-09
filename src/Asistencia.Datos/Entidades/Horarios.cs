namespace Asistencia.Datos.Entidades;

// Modelo de horarios, tomado de Cronos como punto de partida.
// Las horas se guardan como minutos desde la medianoche del dia de la jornada, igual que Cronos:
// 420 = 07:00, 1320 = 22:00 y un valor mayor a 1440 cae en el dia siguiente (1800 = 06:00).
// Donde Cronos usa -9999 o -1 como "sin valor", aca queda NULL.

/// <summary>Conceptos de liquidacion (Hs Normales, Hs Extras 50, Hs Extras 100, ...).</summary>
public class Concepto
{
    public int Id { get; set; }
    public required string Codigo { get; set; }
    public required string Etiqueta { get; set; }
    /// <summary>H = horas, V = veces/dias.</summary>
    public required string Tipo { get; set; }
    /// <summary>Unidad de redondeo en minutos (con_ul de Cronos).</summary>
    public int UnidadMinutos { get; set; }
    public int ToleranciaMinutos { get; set; }
    public int? CronosId { get; set; }
}

/// <summary>Como son las jornadas del horario (manual de Asis XXI: corridas, partidas o flexibles).</summary>
/// <summary>Sabado ingles: que pasa con lo trabajado desde las 13 (o la hora de Configuracion).</summary>
public static class ModoSabado
{
    /// <summary>Todo al 100, tambien las horas del horario (central, como Cronos).</summary>
    public const string TodoAl100 = "T";
    /// <summary>Solo las extras van al 100; las horas del horario siguen siendo normales aunque sean a la tarde.</summary>
    public const string SoloExtras = "E";
    /// <summary>
    /// Sucursales: las normales del sabado son las de antes de las 13 (lo que pase de la jornada, al 50); todo lo de la tarde va al
    /// 100, y lo que falte de la jornada se compensa con la tarde a mitad de valor (una hora al 100 vale dos normales).
    /// Ejemplo: 9:30 a 17:30 = 3:30 normales + 0:15 de la tarde que completan las 4; quedan 4,25 al 100.
    /// </summary>
    public const string CompensaConLaTarde = "C";
    /// <summary>
    /// Personal de fin de semana (trabaja sabados, domingos y feriados): el sabado y el domingo son dias comunes de su jornada.
    /// Nada pasa al 100 por ser sabado a la tarde o domingo; las horas de mas son extras al 50.
    /// </summary>
    public const string FinDeSemana = "F";

    public static readonly Dictionary<string, string> Nombres = new()
    {
        [TodoAl100] = "Desde las 13, todo al 100 (también las horas del horario)",
        [SoloExtras] = "Desde las 13, solo las extras al 100",
        [CompensaConLaTarde] = "Sucursales: la tarde al 100 y lo que falta de la mañana se compensa con la tarde",
        [FinDeSemana] = "Fin de semana de jornada normal: sábado y domingo como días comunes (nada al 100)",
    };
}

public static class TipoHorario
{
    /// <summary>Un periodo de trabajo, con una pausa flexible opcional.</summary>
    public const string Corrido = "CORRIDO";
    /// <summary>Dos periodos de trabajo: la pausa queda fija entre ambos.</summary>
    public const string Partido = "PARTIDO";
    /// <summary>Sin horario: cuenta horas trabajadas con topes por concepto.</summary>
    public const string Flexible = "FLEXIBLE";
}

/// <summary>Como se descuenta la pausa de las jornadas corridas.</summary>
public static class DescuentoPausa
{
    public const string No = "N";
    /// <summary>Siempre se descuenta el tiempo de pausa de la jornada.</summary>
    public const string Teorica = "T";
    /// <summary>Se descuenta la pausa que la persona se tomo.</summary>
    public const string Real = "R";
    /// <summary>
    /// Horario flexible sin control de las salidas: cuenta de la primera a la ultima fichada del dia (el almuerzo no se
    /// descuenta), como Cronos con la pausa sin control.
    /// </summary>
    public const string SinControl = "S";
}

/// <summary>Como se calculan las horas nocturnas de un horario.</summary>
public static class ModoNocturnas
{
    /// <summary>Con la franja general de Configuracion (21 a 06).</summary>
    public const string General = "G";
    /// <summary>Con una franja propia del horario.</summary>
    public const string Propias = "P";
    /// <summary>No se calculan.</summary>
    public const string No = "N";
}

public class Horario
{
    public int Id { get; set; }
    public required string Codigo { get; set; }
    public required string Descripcion { get; set; }
    public required string Tipo { get; set; }
    /// <summary>
    /// Las jornadas se repiten en ciclo de DiasCiclo dias (rotativo) en lugar de por dia de la semana.
    /// El ciclo arranca en EmpleadoHorario.InicioRotacion (o en el comienzo de la asignacion o novedad).
    /// </summary>
    public bool Rotativo { get; set; }
    /// <summary>
    /// Redondeo de las extras con mas de un periodo en el dia: P = parcial (redondea cada periodo y suma),
    /// T = total (suma y redondea).
    /// </summary>
    public string? Calculo { get; set; }
    public int? HorasFijasMinutos { get; set; }
    public int ToleranciaEntrada1 { get; set; }
    public int ToleranciaEntrada2 { get; set; }
    public int ToleranciaSalida1 { get; set; }
    public int ToleranciaSalida2 { get; set; }
    /// <summary>Ver <see cref="DescuentoPausa"/>.</summary>
    public string PausaDescuento { get; set; } = DescuentoPausa.No;
    /// <summary>
    /// Horario cortado (los locales: 9 a 13 y 17 a 21): las salidas durante el dia no se piden justificar. El tiempo afuera igual
    /// no se cuenta como trabajado (para eso es <see cref="DescuentoPausa.SinControl"/>).
    /// </summary>
    public bool SalidasLibres { get; set; }
    public bool PausaPagaExtra { get; set; }
    /// <summary>Horas nocturnas: ver <see cref="ModoNocturnas"/>. Desde/Hasta en minutos del dia (solo con Propias).</summary>
    public string Nocturnas { get; set; } = ModoNocturnas.General;
    public int? NocturnasDesde { get; set; }
    public int? NocturnasHasta { get; set; }
    public bool Activo { get; set; } = true;
    public int? CronosId { get; set; }
    /// <summary>Si es false, el horario se maneja en este sistema y Cronos ya no lo modifica.</summary>
    public bool SincronizaCronos { get; set; } = true;
    /// <summary>Como se pagan las horas del sabado desde las 13 (a quien tiene sabado ingles): ver <see cref="ModoSabado"/>. Null = la configuracion general.</summary>
    public string? ModoSabado { get; set; }
    /// <summary>Notas libres: por ejemplo, el horario de atencion del local y desde cuando rige.</summary>
    public string? Observaciones { get; set; }
    /// <summary>A que asignacion pertenece (Central, Sucursales...): las listas para elegir horario muestran solo esos. Null = de todas.</summary>
    public int? AsignacionId { get; set; }
    public Asignacion? Asignacion { get; set; }
    public List<Jornada> Jornadas { get; set; } = [];

    public int DiasDelCiclo => Jornadas.Sum(j => j.DiasCiclo ?? 0);

    /// <summary>
    /// Jornada que rige en una fecha. En los rotativos, <paramref name="inicioCiclo"/> es el primer dia
    /// de la primera jornada; el ciclo se repite indefinidamente (tambien hacia atras).
    /// </summary>
    public Jornada? JornadaDelDia(DateOnly fecha, DateOnly? inicioCiclo)
    {
        var jornadas = Jornadas.OrderBy(j => j.Orden);
        if (!Rotativo)
        {
            int dia = ((int)fecha.DayOfWeek + 6) % 7; // lunes = 0 ... domingo = 6, como DiasSemana (LMMJVSD)
            return jornadas.FirstOrDefault(j => j.DiasSemana.Length == 7 && j.DiasSemana[dia] == '1');
        }
        int largo = DiasDelCiclo;
        if (largo == 0 || inicioCiclo == null) return null;
        int posicion = ((fecha.DayNumber - inicioCiclo.Value.DayNumber) % largo + largo) % largo;
        foreach (var j in jornadas)
        {
            if (posicion < (j.DiasCiclo ?? 0)) return j;
            posicion -= j.DiasCiclo ?? 0;
        }
        return null;
    }
}

/// <summary>
/// Una regla del horario. Se aplica a los dias de DiasSemana (LMMJVSD, '1' = aplica) o,
/// en horarios rotativos, durante DiasCiclo dias consecutivos siguiendo Orden.
/// </summary>
public class Jornada
{
    /// <summary>Copia para cambiarla solo en un dia (reduccion de jornada) sin tocar la que comparten todos.</summary>
    public Jornada Copia() => (Jornada)MemberwiseClone();

    public int Id { get; set; }
    public int HorarioId { get; set; }
    public int Orden { get; set; }
    /// <summary>LMMJVSD, por ejemplo 1111100 = lunes a viernes.</summary>
    public required string DiasSemana { get; set; }
    /// <summary>Rotativos: cantidad de dias consecutivos de este tramo del ciclo.</summary>
    public int? DiasCiclo { get; set; }
    /// <summary>
    /// Dia que se puede trabajar pero no es obligatorio (por ejemplo, el sabado de FLX.MD): si la persona
    /// no viene, no es ausencia. Dato propio de este sistema: la sincronizacion con Cronos lo conserva.
    /// </summary>
    public bool Optativa { get; set; }
    /// <summary>
    /// Dia compensable (el sabado de las 44 horas semanales): si la persona no viene, no es ausencia, pero sus horas
    /// teoricas se descuentan de las extras de esa misma semana (lo que en Cronos es la columna hDsto). Si viene, sus
    /// extras de la semana se pagan. Dato propio de este sistema: la sincronizacion con Cronos lo conserva.
    /// </summary>
    public bool Compensable { get; set; }

    // Corrido / partido / rotativo
    public int? Entrada1 { get; set; }
    public int? Salida1 { get; set; }
    public int? Entrada2 { get; set; }
    public int? Salida2 { get; set; }
    /// <summary>Desde y hasta que hora se permiten horas extras (jor_exe / jor_exs).</summary>
    public int? VentanaDesde { get; set; }
    public int? VentanaHasta { get; set; }
    public int? PausaDesde { get; set; }
    public int? PausaHasta { get; set; }
    public int? PausaMinutos { get; set; }
    /// <summary>Concepto de las horas trabajadas antes de la entrada (jor_ext1).</summary>
    public int? ConceptoAntesId { get; set; }
    /// <summary>Extras intermedias (jor_ext2): durante la pausa, o entre los dos periodos de una partida.</summary>
    public int? ConceptoDentroId { get; set; }
    /// <summary>Concepto de las horas trabajadas despues de la salida (jor_ext3).</summary>
    public int? ConceptoDespuesId { get; set; }

    // Flexible: los primeros Cantidad1 minutos trabajados van a Concepto1, los siguientes Cantidad2 a Concepto2...
    public int? Concepto1Id { get; set; }
    public int? Cantidad1 { get; set; }
    public int? Concepto2Id { get; set; }
    public int? Cantidad2 { get; set; }
    public int? Concepto3Id { get; set; }
    public int? Cantidad3 { get; set; }
    public int? EntradaTope { get; set; }
    public int? EntradaMinima { get; set; }
    public int? CambioDia { get; set; }

    public int? CronosId { get; set; }
    /// <summary>Tabla de Cronos de origen: corridas, flexibles o partidas.</summary>
    public string? CronosTabla { get; set; }
}

/// <summary>Horario habitual del empleado, con vigencia.</summary>
public class EmpleadoHorario
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int HorarioId { get; set; }
    public Horario? Horario { get; set; }
    public DateOnly VigenteDesde { get; set; }
    public DateOnly? VigenteHasta { get; set; }
    /// <summary>Horarios rotativos: dia en que la persona empieza la primera jornada del ciclo. NULL = VigenteDesde.</summary>
    public DateOnly? InicioRotacion { get; set; }
    /// <summary>Quien la asigno desde el panel (vacio = vino de Cronos). Cronos no cambia una asignacion hecha aca.</summary>
    public string? Usuario { get; set; }
    public DateTime? CreadoEn { get; set; }
    public string? Observacion { get; set; }
}

public class Feriado
{
    public int Id { get; set; }
    public DateOnly Fecha { get; set; }
    public required string Descripcion { get; set; }
    public bool PagaNormales { get; set; }
    public bool PagaFeriado { get; set; }
    public bool CruceDia { get; set; }
    public int? CronosId { get; set; }
    /// <summary>Si es false, se edito o se quito en este sistema y Cronos ya no lo cambia ni lo vuelve a cargar.</summary>
    public bool SincronizaCronos { get; set; } = true;
    /// <summary>Un feriado de Cronos quitado en este sistema queda guardado pero no se aplica.</summary>
    public bool Activo { get; set; } = true;
    /// <summary>
    /// Secciones a las que se aplica; vacio = a todas. Sirve cuando un sector se toma el feriado otro dia por
    /// produccion: el feriado del dia original queda para unas secciones y se carga otro dia para las demas.
    /// </summary>
    public List<int> Secciones { get; set; } = [];
    public string? ModificadoPor { get; set; }
    public DateTime? ModificadoEn { get; set; }

    public bool AplicaA(int? seccionId) => Secciones.Count == 0 || seccionId is int s && Secciones.Contains(s);
}

/// <summary>
/// Feriado trabajado como dia comun y compensado con otro dia, por persona: el que trabajo el feriado no viene el sabado
/// (para tener el fin de semana entero y no cortar la produccion). Para esa persona el feriado es un dia comun y el dia
/// que se toma a cambio es su feriado. En Cronos se hacia tachando a mano el descuento del sabado.
/// </summary>
public class FeriadoCompensado
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    /// <summary>Dia del feriado, que para esta persona se trabaja como un dia comun.</summary>
    public DateOnly Fecha { get; set; }
    /// <summary>Dia que se toma a cambio: para esta persona es feriado.</summary>
    public DateOnly Compensa { get; set; }
    public required string Usuario { get; set; }
    public DateTime CreadoEn { get; set; }
}

public class Justificacion
{
    public int Id { get; set; }
    public required string Codigo { get; set; }
    public required string Descripcion { get; set; }
    public bool PagaHoras { get; set; }
    public string? ExportacionHoras { get; set; }
    public string? ExportacionVeces { get; set; }
    public int? CronosId { get; set; }
    /// <summary>
    /// Dias corridos que cubre (certificado "CM X 48 HS" = 2): al cargarlo se completa el "hasta" solo.
    /// Vacio = se indica desde y hasta en cada carga (vacaciones, ART...). Es propio de este sistema: Cronos no lo cambia.
    /// </summary>
    public int? DiasQueCubre { get; set; }
    /// <summary>
    /// Tope en horas de una salida con este motivo (consulta familiar: 4): al justificarla se cubre hasta ese tope desde que salio
    /// y lo que pase queda sin justificar. Vacio = cubre la salida entera. Excluye a <see cref="DiasQueCubre"/>.
    /// </summary>
    public int? HorasQueCubre { get; set; }
    /// <summary>Hay que adjuntar el comprobante (foto o PDF del certificado) al cargarlo.</summary>
    public bool PideComprobante { get; set; }
    /// <summary>
    /// Una salida durante el dia justificada con este motivo cuenta como tiempo trabajado (laboratorio, consulta medica): no
    /// se descuenta de las horas del dia y puede dar extras. Es propio de este sistema: Cronos no lo cambia.
    /// </summary>
    public bool SalidaCuentaTrabajada { get; set; }
}

/// <summary>Comprobante de una novedad (certificado medico, constancia...): foto o PDF, guardado en la base.</summary>
public class NovedadAdjunto
{
    public int Id { get; set; }
    public int NovedadId { get; set; }
    public Novedad? Novedad { get; set; }
    public required string Nombre { get; set; }
    public required string TipoContenido { get; set; }
    public required byte[] Contenido { get; set; }
    public int Tamano { get; set; }
    public string? SubidoPor { get; set; }
    public DateTime SubidoEn { get; set; }
}

public static class TipoNovedad
{
    /// <summary>Justificacion (vacaciones, enfermedad, ...).</summary>
    public const string Justificacion = "J";
    /// <summary>Cambio temporal de horario.</summary>
    public const string CambioHorario = "H";
    /// <summary>Anormalidad.</summary>
    public const string Anormalidad = "A";
    /// <summary>Feriado propio de la empresa.</summary>
    public const string Feriado = "F";
}

/// <summary>Excepcion por un rango de fechas: justificacion o cambio de horario.</summary>
public class Novedad
{
    public int Id { get; set; }
    public required string Tipo { get; set; }
    public required string Descripcion { get; set; }
    public DateOnly Desde { get; set; }
    public DateOnly Hasta { get; set; }
    /// <summary>LMMJVSD dentro del rango.</summary>
    public required string DiasSemana { get; set; }
    public int? HorarioId { get; set; }
    public Horario? Horario { get; set; }
    public int? JustificacionId { get; set; }
    public Justificacion? Justificacion { get; set; }
    public int? Anormalidad { get; set; }
    public bool FeriadoPagaNormales { get; set; }
    public bool FeriadoPagaExtras { get; set; }
    public bool FeriadoCruceDia { get; set; }
    public int? CronosId { get; set; }
    /// <summary>Si es false, se corrigio en este sistema y Cronos ya no la modifica.</summary>
    public bool SincronizaCronos { get; set; } = true;
    public string? Observacion { get; set; }
    /// <summary>Quien la cargo en este sistema (vacio = vino de Cronos).</summary>
    public string? Usuario { get; set; }
    public DateTime? CreadoEn { get; set; }
    /// <summary>Una novedad no se borra: se anula y queda registrado quien lo hizo.</summary>
    public DateTime? AnuladaEn { get; set; }
    public string? AnuladaPor { get; set; }
    public List<Empleado> Empleados { get; set; } = [];
}

/// <summary>
/// Quien cargo o edito una novedad en Cronos y cuando, copiado de la auditoria de Cronos.
/// Se busca por el id de Cronos (no por la novedad) porque la auditoria puede llegar antes que la novedad o quedar de una ya borrada.
/// </summary>
public class NovedadCronosHistorial
{
    /// <summary>El id del registro de auditoria en Cronos: la proxima sincronizacion sigue desde el mayor.</summary>
    public long Id { get; set; }
    public int CronosNovedadId { get; set; }
    /// <summary>Hora local de Cronos.</summary>
    public DateTime Fecha { get; set; }
    /// <summary>"Alta" o "Edicion", como lo anota Cronos.</summary>
    public required string Accion { get; set; }
    public required string Usuario { get; set; }
}
