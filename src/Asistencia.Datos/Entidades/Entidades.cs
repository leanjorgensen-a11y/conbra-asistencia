namespace Asistencia.Datos.Entidades;

/// <summary>Reloj fisico. Se identifica por IP + numero de equipo configurado en el reloj.</summary>
public class Reloj
{
    public int Id { get; set; }
    public required string Nombre { get; set; }
    public required string Ip { get; set; }
    public int? Puerto { get; set; }
    public int NumeroEquipo { get; set; }
    public string? Serie { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>Modelo: HF19N (planta, lector propio) o A300 (locales, CrossChex).</summary>
    public string Tipo { get; set; } = TipoReloj.Hf19n;
    /// <summary>A que asignacion pertenece (Central, Sucursales): sus fichadas son de quienes estaban en esa asignacion. Null = de todas.</summary>
    public int? AsignacionId { get; set; }
    public Asignacion? Asignacion { get; set; }
    /// <summary>registradores.idreloj en Cronos.</summary>
    public int? CronosId { get; set; }
    /// <summary>Si es false, el reloj se maneja en este sistema y la sincronizacion con Cronos ya no lo modifica.</summary>
    public bool SincronizaCronos { get; set; } = true;

    // Descarga directa desde este sistema (Asistencia.Conector)
    public bool DescargaDirecta { get; set; }
    /// <summary>
    /// A300: bajar solo los registros sin leer y marcarlos como leidos, en vez de leer la memoria entera. Para relojes lentos
    /// (firmware viejo): desde ahi Asis es su unica fuente y CrossChex ya no recibe esas fichadas.
    /// </summary>
    public bool SoloRegistrosNuevos { get; set; }
    public int IntervaloMinutos { get; set; } = 60;
    /// <summary>Franja horaria en la que se descarga (vacio = todo el dia).</summary>
    public TimeOnly? DescargaDesde { get; set; }
    public TimeOnly? DescargaHasta { get; set; }
    /// <summary>Clave de comunicacion del reloj, cifrada (Proteccion). Vacio = la clave general del conector.</summary>
    public string? ClaveCifrada { get; set; }
    public DateTime? UltimaDescargaEn { get; set; }
    public string? UltimaDescargaResultado { get; set; }
    public bool UltimaDescargaOk { get; set; }

    // Hora del reloj: se mide en cada descarga (segundos que adelanta, o atrasa si es negativo, respecto del servidor).
    public int? DesfaseSegundos { get; set; }
    public DateTime? DesfaseLeidoEn { get; set; }
    /// <summary>Pedido desde el panel: el conector lo pone en hora en el proximo minuto.</summary>
    public bool PuestaEnHoraPedida { get; set; }
    /// <summary>Por que se pidio (MotivoAjuste); null es un pedido desde el panel.</summary>
    public string? PuestaEnHoraMotivo { get; set; }
    /// <summary>Ultima puesta en hora (automatica o pedida), haya salido bien o no.</summary>
    public DateTime? PuestaEnHoraEn { get; set; }
    public string? PuestaEnHoraResultado { get; set; }

    // Personas enroladas y bloqueo de las dadas de baja (ver RelojEnrolado y RelojBloqueo).
    /// <summary>Ultima lectura de la lista de usuarios del reloj, haya salido bien o no.</summary>
    public DateTime? UsuariosLeidosEn { get; set; }
    public string? UsuariosResultado { get; set; }
    /// <summary>Ultima vez que se bloquearon o habilitaron personas en el reloj.</summary>
    public DateTime? BloqueosEn { get; set; }
    public string? BloqueosResultado { get; set; }
    /// <summary>
    /// Ultima vez que se copiaron a Asis las credenciales de este reloj que faltaban (copia de seguridad), y el resultado.
    /// </summary>
    public DateTime? RespaldoEn { get; set; }
    public string? RespaldoResultado { get; set; }
    /// <summary>
    /// La ultima lista vino casi vacia (reloj borrado o reemplazado) y no se guardo, para no perder quien estaba. Se
    /// resuelve desde el panel: restaurar desde Asis o aceptar la lista nueva (ListaNuevaAceptada).
    /// </summary>
    public bool ListaRechazada { get; set; }
    /// <summary>Pedido desde el panel: la proxima lista se guarda aunque venga casi vacia.</summary>
    public bool ListaNuevaAceptada { get; set; }

    /// <summary>
    /// A300: PIN que Asis le puso al administrador del reloj (999999) al cerrar el ultimo acceso, cifrado (Proteccion). Nadie
    /// lo conoce: solo un administrador de Asis puede verlo, y queda auditado. Null = Asis todavia no lo cambio.
    /// </summary>
    public string? PinAdminCifrado { get; set; }
    public DateTime? PinAdminEn { get; set; }

    // Lo que informa el reloj al conectarse (A300): se actualiza en cada conexion del Conector.
    /// <summary>Modelo (TC-A-N, OA1000...).</summary>
    public string? Modelo { get; set; }
    /// <summary>Version de firmware (06.62, 03.31.A1, 05.52...): de esto depende como se lee y escribe cada reloj.</summary>
    public string? Firmware { get; set; }
    /// <summary>DevTypeFlag en hexadecimal (0x40 = legajo de texto).</summary>
    public string? TipoFlag { get; set; }
    public DateTime? FirmwareLeidoEn { get; set; }

    // Red: el Conector le hace ping cada minuto (Asistencia.Datos.Calculo.EstadoRed). Ver RelojCaida.
    /// <summary>true = responde, false = caido (sin respuesta en varios ciclos seguidos), null = todavia no se midio.</summary>
    public bool? Responde { get; set; }
    /// <summary>Desde cuando esta en el estado actual (arriba o caido).</summary>
    public DateTime? RespondeDesde { get; set; }
    public DateTime? PingEn { get; set; }
    /// <summary>Tiempo de respuesta del ultimo ping que contesto, en milisegundos.</summary>
    public int? PingMs { get; set; }

    public DateTime CreadoEn { get; set; }

    /// <summary>Si toca descargarlo ahora segun su intervalo y su franja horaria.</summary>
    public bool TocaDescargar(DateTime ahora)
    {
        if (!Activo || !DescargaDirecta) return false;
        var hora = TimeOnly.FromDateTime(ahora);
        if (DescargaDesde is TimeOnly d && DescargaHasta is TimeOnly h)
        {
            bool dentro = d <= h ? hora >= d && hora <= h : hora >= d || hora <= h; // franja que cruza la medianoche
            if (!dentro) return false;
        }
        return UltimaDescargaEn == null || (ahora - UltimaDescargaEn.Value).TotalMinutes >= Math.Max(5, IntervaloMinutos);
    }

    /// <summary>
    /// Pide una descarga en el proximo ciclo sin borrar la fecha de la ultima: con la fecha en null el panel avisa "descarga
    /// atrasada: nunca" y el conector baja toda la memoria del reloj. Corre la fecha lo justo para que toque por el intervalo.
    /// </summary>
    public void PedirDescarga(DateTime ahora)
    {
        var debida = ahora.AddMinutes(-Math.Max(5, IntervaloMinutos));
        if (UltimaDescargaEn is DateTime u && u > debida) UltimaDescargaEn = debida;
    }

    /// <summary>Margen despues de cada horario de puesta en hora para hacerla (si el conector estuvo parado, no se hace tarde).</summary>
    public static readonly TimeSpan VentanaPuestaEnHora = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Desfase que no es deriva sino un reloj que perdio la hora (corte de luz con la pila gastada): se corrige apenas se
    /// mide, sin esperar al horario programado, para que no fiche toda la manana con la hora mal.
    /// </summary>
    public const int DesfaseGrandeSegundos = 5 * 60;

    /// <summary>
    /// Si hay que ponerlo en hora ahora: cuando se pidio desde el panel (o al volver de una caida, ver ServicioPingRelojes),
    /// enseguida si el ultimo desfase medido es grande (<see cref="DesfaseGrandeSegundos"/>), o en uno de los horarios
    /// programados si el ultimo desfase medido (en las ultimas 2 horas) supera el umbral. Una sola vez por horario.
    /// </summary>
    /// <summary>Por que le toca ponerse en hora (llamar cuando <see cref="TocaPonerEnHora"/> dio true).</summary>
    public string MotivoPuestaEnHora() =>
        PuestaEnHoraPedida ? PuestaEnHoraMotivo ?? MotivoAjuste.Pedido
        : DesfaseSegundos is int d && Math.Abs(d) > DesfaseGrandeSegundos ? MotivoAjuste.Desfase
        : MotivoAjuste.Horario;

    /// <summary>
    /// Anota una puesta en hora hecha por el conector: deja el reloj al dia y devuelve la fila para el historial.
    /// </summary>
    public RelojAjuste AnotarPuestaEnHora(string motivo, bool ok, int? desfase, int? desfaseDespues, string? resultado, DateTime ahora)
    {
        var antes = desfase ?? DesfaseSegundos;
        PuestaEnHoraPedida = false;
        PuestaEnHoraMotivo = null;
        PuestaEnHoraEn = ahora;
        PuestaEnHoraResultado = resultado;
        if (ok && desfaseDespues is int despues) { DesfaseSegundos = despues; DesfaseLeidoEn = ahora; }
        return new RelojAjuste { RelojId = Id, En = ahora, Motivo = motivo, DesfaseSegundos = antes, Ok = ok, Resultado = resultado };
    }

    public bool TocaPonerEnHora(DateTime ahora, IEnumerable<TimeOnly> horarios, int umbralSegundos)
    {
        if (!Activo) return false;
        // Pedida desde el panel: aunque no se descargue desde Asis (un reloj de prueba, o uno que todavia descarga Cronos).
        if (PuestaEnHoraPedida) return true;
        if (!DescargaDirecta) return false;
        if (DesfaseSegundos is not int d || Math.Abs(d) <= umbralSegundos) return false;
        if (DesfaseLeidoEn is not DateTime leido || ahora - leido > TimeSpan.FromHours(2)) return false;
        // Una vez por medicion: si la puesta fallo, se reintenta cuando la proxima descarga lo vuelva a medir.
        if (Math.Abs(d) > DesfaseGrandeSegundos && (PuestaEnHoraEn == null || PuestaEnHoraEn < leido)) return true;
        foreach (var h in horarios)
        {
            var desde = ahora.Date + h.ToTimeSpan();
            if (ahora >= desde && ahora < desde + VentanaPuestaEnHora && (PuestaEnHoraEn == null || PuestaEnHoraEn < desde)) return true;
        }
        return false;
    }
}

/// <summary>Desfase de la hora de un reloj, en palabras: "adelanta 45 s", "atrasa 2 min 10 s", "en hora".</summary>
public static class HoraReloj
{
    public static string Texto(int? segundos, bool pasado = false) => segundos switch
    {
        null => "sin dato de hora",
        0 => "en hora",
        int s => (s > 0 ? (pasado ? "adelantaba " : "adelanta ") : (pasado ? "atrasaba " : "atrasa ")) +
                 (Math.Abs(s) >= 60 ? $"{Math.Abs(s) / 60} min" + (Math.Abs(s) % 60 > 0 ? $" {Math.Abs(s) % 60} s" : "") : $"{Math.Abs(s)} s"),
    };
}

public static class TipoReloj
{
    public const string Hf19n = "HF19N";
    public const string A300 = "A300";
}

/// <summary>
/// Empleado. NumeroReloj es el ID que devuelve el reloj (CSV.usuario_id_raw),
/// equivalente a personas.per_numero de Cronos.
/// </summary>
public class Empleado
{
    public int Id { get; set; }
    public int NumeroReloj { get; set; }
    public string? Apellido { get; set; }
    public string? Nombre { get; set; }
    public string? Documento { get; set; }
    public string? Legajo { get; set; }
    public string? Cuil { get; set; }
    public DateOnly? FechaAlta { get; set; }
    /// <summary>
    /// Ingreso real a la empresa (lo lleva RRHH; vino de Bragatex). La FechaAlta de Cronos muchas veces es el dia en que
    /// se cargo a la persona en Cronos, no el ingreso. Es propio de este sistema: Cronos no lo cambia.
    /// </summary>
    public DateOnly? FechaIngreso { get; set; }
    /// <summary>Antiguedad reconocida (vacaciones): si esta, la antiguedad se cuenta desde aca y no desde el ingreso.</summary>
    public DateOnly? FechaReconocida { get; set; }
    /// <summary>Ingreso para vacaciones y antiguedad: el real si esta cargado, si no el alta de Cronos.</summary>
    public DateOnly? Ingreso => FechaIngreso ?? FechaAlta;
    public DateOnly? FechaBaja { get; set; }
    public int? SeccionId { get; set; }
    public Seccion? Seccion { get; set; }
    /// <summary>El sector se cambio desde Asis: la sincronizacion con Cronos ya no lo toca.</summary>
    public bool SectorDesdeAsis { get; set; }
    /// <summary>Asignacion (Central, Locales...): propia de este sistema, Cronos no la tiene ni la cambia.</summary>
    public int? AsignacionId { get; set; }
    public Asignacion? Asignacion { get; set; }
    /// <summary>Si se le calculan horas extras (per_extras de Cronos).</summary>
    public bool CalculaExtras { get; set; } = true;
    /// <summary>Sabado ingles: horas del sabado desde cierta hora pagan otro concepto (per_sabado_ingles).</summary>
    public bool SabadoIngles { get; set; }
    /// <summary>Extras o sabado ingles se cambiaron desde Asis: la sincronizacion con Cronos ya no los toca.</summary>
    public bool CondicionesDesdeAsis { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>
    /// No ficha (no usa reloj: administracion, viajantes...): esta en el padron, con sus vacaciones y novedades, pero
    /// el fichero no le controla la asistencia (nunca figura ausente). Es propio de este sistema: Cronos no lo cambia.
    /// </summary>
    public bool NoFicha { get; set; }
    /// <summary>
    /// Alta o baja hecha desde el panel: manda sobre lo que diga Cronos (NULL = lo decide Cronos).
    /// </summary>
    public bool? ActivoDesdePanel { get; set; }
    public string? MotivoBaja { get; set; }
    /// <summary>Quien dio de baja o reactivo desde el panel, y cuando.</summary>
    public string? EstadoCambiadoPor { get; set; }
    public DateTime? EstadoCambiadoEn { get; set; }
    /// <summary>personas.idpersona en Cronos, mientras convivan ambos sistemas.</summary>
    public int? CronosIdPersona { get; set; }

    // Datos de legajo: propios de este sistema (Cronos no los tiene cargados ni los cambia).
    public DateOnly? FechaNacimiento { get; set; }
    /// <summary>F, M o X.</summary>
    public string? Sexo { get; set; }
    public string? EstadoCivil { get; set; }
    public string? Nacionalidad { get; set; }
    /// <summary>Calle, numero, piso y departamento.</summary>
    public string? Domicilio { get; set; }
    public string? Localidad { get; set; }
    public string? Provincia { get; set; }
    public string? CodigoPostal { get; set; }
    public string? Telefono { get; set; }
    public string? Mail { get; set; }
    public string? ContactoEmergencia { get; set; }
    public string? TelefonoEmergencia { get; set; }
    public string? ObraSocial { get; set; }
    /// <summary>Puesto o categoria (convenio).</summary>
    public string? Puesto { get; set; }
    public string? NotasLegajo { get; set; }

    /// <summary>Cuando se subio la foto (EmpleadoFoto); null = sin foto. Va en la direccion de la imagen para el cache.</summary>
    public DateTime? FotoActualizada { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

/// <summary>
/// Numero enrolado en un reloj, segun la ultima lectura de su lista de usuarios (se reemplaza entera en cada lectura).
/// Respaldos: los tipos de credencial que tiene (en los HF19N: 0-9 huellas, 11 tarjeta, 17 cara; 15, 50 y 51 sin identificar).
/// </summary>
public class RelojEnrolado
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public int NumeroReloj { get; set; }
    public required string Respaldos { get; set; }
    /// <summary>Tiene privilegio de administrador en el reloj (entra al menu): nunca se bloquea ni se borra.</summary>
    public bool Administrador { get; set; }
    public DateTime LeidoEn { get; set; }
}

/// <summary>
/// Numero con todas sus credenciales inhabilitadas en un reloj porque la persona esta dada de baja. Si se reactiva, el
/// conector las vuelve a habilitar y borra la fila. El reloj no informa este estado (su lista sigue diciendo
/// "habilitado"), por eso se guarda aca.
/// </summary>
public class RelojBloqueo
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public int NumeroReloj { get; set; }
    public DateTime BloqueadoEn { get; set; }
    /// <summary>OK o NO_ENROLADO (no estaba en el reloj al momento de bloquear).</summary>
    public required string Resultado { get; set; }
}

/// <summary>
/// Pedido de grabar (o quitar) la tarjeta de una persona en un reloj. Lo hace el conector; queda como historial.
/// </summary>
/// <summary>
/// Acceso al menu de administrador de un reloj A300 para enrolar en el local: Asis le pone un PIN al administrador del
/// reloj (999999), se lo pasan al encargado y, al cerrar, le pone otro que nadie conoce. Queda como historial.
/// </summary>
public class RelojAcceso
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    /// <summary>Ver EstadoAcceso.</summary>
    public string Estado { get; set; } = EstadoAcceso.Abriendo;
    /// <summary>Para que se abre (a quien se enrola). Opcional.</summary>
    public string? Motivo { get; set; }
    /// <summary>PIN que se le pasa al encargado, cifrado. Se muestra mientras el acceso esta abierto.</summary>
    public string? PinCifrado { get; set; }
    public DateTime PedidoEn { get; set; }
    public string? PedidoPor { get; set; }
    /// <summary>Cuando el reloj quedo con el PIN del encargado.</summary>
    public DateTime? AbiertoEn { get; set; }
    /// <summary>Si nadie lo cierra antes, el conector lo cierra solo a esta hora.</summary>
    public DateTime VenceEn { get; set; }
    public DateTime? CierrePedidoEn { get; set; }
    /// <summary>Quien lo cerro; "(vencido)" si se cerro solo.</summary>
    public string? CerradoPor { get; set; }
    /// <summary>Cuando el reloj quedo con un PIN que nadie conoce.</summary>
    public DateTime? CerradoEn { get; set; }
    public DateTime? IntentoEn { get; set; }
    public int Intentos { get; set; }
    public string? Resultado { get; set; }
}

/// <summary>Periodo en que un reloj no respondio al ping (Hasta null = sigue caido).</summary>
/// <summary>
/// Una puesta en hora de un reloj (automatica o pedida), con el desfase que tenia. Sirve para ver que relojes pierden la
/// hora seguido (pila gastada, ver PilaReloj).
/// </summary>
public class RelojAjuste
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public DateTime En { get; set; }
    /// <summary>MotivoAjuste.</summary>
    public string Motivo { get; set; } = MotivoAjuste.Pedido;
    /// <summary>Lo que adelantaba (o atrasaba, negativo) antes de ponerlo en hora, si se pudo medir.</summary>
    public int? DesfaseSegundos { get; set; }
    public bool Ok { get; set; }
    public string? Resultado { get; set; }
}

public static class MotivoAjuste
{
    public const string Pedido = "pedido", Caida = "caida", Desfase = "desfase", Horario = "horario";

    public static string Texto(string motivo) => motivo switch
    {
        Pedido => "pedido desde el panel",
        Caida => "volvió de una caída",
        Desfase => "había perdido la hora",
        Horario => "ajuste programado",
        _ => motivo,
    };
}

public class RelojCaida
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public DateTime Desde { get; set; }
    public DateTime? Hasta { get; set; }
}

public static class EstadoAcceso
{
    /// <summary>Pedido: el conector baja las fichadas y pone el PIN del encargado.</summary>
    public const string Abriendo = "Abriendo";
    /// <summary>El reloj tiene el PIN del encargado.</summary>
    public const string Abierto = "Abierto";
    /// <summary>Pedido de cierre (o vencido): el conector pone un PIN nuevo. Se reintenta hasta que quede.</summary>
    public const string Cerrando = "Cerrando";
    public const string Cerrado = "Cerrado";
    /// <summary>No se pudo abrir (el reloj sigue con el PIN de antes). No se reintenta solo.</summary>
    public const string NoAbrio = "NoAbrio";
    /// <summary>Se cancelo antes de que el conector lo abriera.</summary>
    public const string Cancelado = "Cancelado";

    public static bool Pendiente(string estado) => estado is Abriendo or Abierto or Cerrando;
}

public class RelojTarjeta
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int NumeroReloj { get; set; }
    /// <summary>Numero largo de la tarjeta (ver Calculo.Tarjetas). 0 = quitarle la tarjeta.</summary>
    public long Tarjeta { get; set; }
    public DateTime PedidoEn { get; set; }
    public string? PedidoPor { get; set; }
    /// <summary>Ultimo intento del conector (se reintenta cada 10 minutos si fallo).</summary>
    public DateTime? IntentoEn { get; set; }
    /// <summary>Cuando quedo grabada. Null = pendiente.</summary>
    public DateTime? GrabadaEn { get; set; }
    /// <summary>Tarjeta que tenia antes en ese reloj (0 = ninguna).</summary>
    public long? Anterior { get; set; }
    public string? Resultado { get; set; }
    /// <summary>Reemplazado por un pedido posterior antes de grabarse.</summary>
    public bool Cancelado { get; set; }
}

/// <summary>
/// Credencial (cara, huella, tarjeta o clave) que el conector tiene que escribir en un reloj desde la copia de Asis: para
/// enrolar a alguien en un reloj nuevo de su orden de enrolamiento sin que vaya hasta el reloj, o para restaurar un reloj
/// borrado o reemplazado. Nunca pisa una credencial que el reloj ya tiene. Queda como historial.
/// </summary>
public class RelojCopia
{
    public int Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int NumeroReloj { get; set; }
    /// <summary>Respaldo del reloj: 0-9 huella, 11 tarjeta, 15 clave, 17 cara.</summary>
    public int Respaldo { get; set; }
    /// <summary>Ver <see cref="MotivoCopia"/>.</summary>
    public required string Motivo { get; set; }
    public DateTime PedidoEn { get; set; }
    public string? PedidoPor { get; set; }
    /// <summary>Ultimo intento del conector (se reintenta cada 10 minutos si fallo).</summary>
    public DateTime? IntentoEn { get; set; }
    public int Intentos { get; set; }
    /// <summary>Cuando quedo escrita (o se vio que el reloj ya la tenia). Null = pendiente.</summary>
    public DateTime? HechaEn { get; set; }
    public string? Resultado { get; set; }
    /// <summary>No se hace mas: la persona se dio de baja, se quito el reloj de la orden o se agotaron los intentos.</summary>
    public bool Cancelado { get; set; }
}

/// <summary>
/// Un respaldo de la base, anotado por el script de respaldo diario (03_respaldo.ps1) al terminar: el panel no puede ver la
/// carpeta de respaldos ni el NAS, asi que se entera por aca. Si falta el de un dia, el respaldo no corrio o fallo antes de anotar.
/// </summary>
public class Respaldo
{
    public int Id { get; set; }
    /// <summary>Hora local del servidor al terminar.</summary>
    public DateTime Fecha { get; set; }
    public required string Archivo { get; set; }
    public long Bytes { get; set; }
    public int Segundos { get; set; }
    /// <summary>Respaldos guardados en el servidor (despues de borrar los viejos).</summary>
    public int EnServidor { get; set; }
    /// <summary>Copia al NAS: null = no hay NAS registrado.</summary>
    public bool? NasOk { get; set; }
    public int? EnNas { get; set; }
    public string? Mensaje { get; set; }
}

/// <summary>Ultima señal de vida de un servicio (el Conector la anota cada minuto).</summary>
public class Latido
{
    public required string Servicio { get; set; }
    public DateTime UltimoEn { get; set; }
    /// <summary>Cuando arranco el servicio y cuando arranco el equipo (Windows).</summary>
    public DateTime IniciadoEn { get; set; }
    public DateTime EquipoIniciadoEn { get; set; }
}

/// <summary>
/// Un periodo en que el servidor (o el Conector) estuvo apagado: desde la ultima señal de vida hasta que volvio a arrancar.
/// Lo anota el Conector al arrancar; el motivo sale del registro de eventos de Windows (apagado normal, reinicio pedido por
/// alguien, o apagado inesperado: corte de luz o cuelgue).
/// </summary>
public class CorteServidor
{
    public int Id { get; set; }
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    /// <summary>Ver <see cref="TipoCorte"/>.</summary>
    public required string Tipo { get; set; }
    public string? Motivo { get; set; }
    /// <summary>LATIDO (lo vio el Conector) o EVENTOS (historial leido de Windows).</summary>
    public required string Origen { get; set; }
    public int Minutos => (int)Math.Round((Hasta - Desde).TotalMinutes);
}

public static class TipoCorte
{
    public const string Inesperado = "INESPERADO";
    public const string Apagado = "APAGADO";
    public const string Conector = "CONECTOR";
    public static string Nombre(string tipo) => tipo switch
    {
        Inesperado => "Apagado inesperado (corte de luz o cuelgue)",
        Apagado => "Servidor apagado o reiniciado",
        _ => "Conector detenido (el servidor siguió prendido)",
    };
}

public static class MotivoCopia
{
    public const string Enrolamiento = "ENROLAMIENTO";
    public const string Restauracion = "RESTAURACION";
}

/// <summary>
/// Bloqueo de una persona activa en todos los relojes (sancion, suspension u otro motivo): el conector le inhabilita las
/// credenciales mientras esta vigente y se las vuelve a habilitar al terminar o al levantarlo.
/// </summary>
public class EmpleadoBloqueo
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    /// <summary>Primer dia bloqueado.</summary>
    public DateOnly Desde { get; set; }
    /// <summary>Ultimo dia bloqueado (inclusive). Null = hasta que alguien lo levante.</summary>
    public DateOnly? Hasta { get; set; }
    public required string Motivo { get; set; }
    public string? CreadoPor { get; set; }
    public DateTime CreadoEn { get; set; }
    /// <summary>Levantado a mano antes de terminar (o sin fecha de fin).</summary>
    public DateTime? LevantadoEn { get; set; }
    public string? LevantadoPor { get; set; }

    public bool Vigente(DateOnly hoy) => LevantadoEn == null && Desde <= hoy && (Hasta == null || hoy <= Hasta);
    /// <summary>Vigente o por empezar: el que se muestra en la ficha.</summary>
    public bool Pendiente(DateOnly hoy) => LevantadoEn == null && (Hasta == null || hoy <= Hasta);
}

/// <summary>
/// Reduccion de la jornada de una persona por un tiempo (lactancia: un año, una hora menos cada 8). No es una novedad del dia:
/// convive con cualquier otra (vacaciones, certificados). Mientras esta vigente, el dia le pide menos horas normales y lo que
/// trabaje de mas va como extra. Ver Calculo.ReduccionJornada.
/// </summary>
public class EmpleadoReduccion
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    /// <summary>Por ahora solo <see cref="MotivosReduccion.Lactancia"/>.</summary>
    public required string Motivo { get; set; }
    /// <summary>Primer y ultimo dia (inclusive).</summary>
    public DateOnly Desde { get; set; }
    public DateOnly Hasta { get; set; }
    /// <summary>Minutos menos por cada 8 horas de jornada (proporcional: 60 en 8 h, 30 en 4 h). Se toma de la configuracion al cargarla.</summary>
    public int MinutosPorJornada { get; set; }
    public string? Observacion { get; set; }
    public string? CreadoPor { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? AnuladaEn { get; set; }
    public string? AnuladaPor { get; set; }

    public bool Vigente(DateOnly dia) => AnuladaEn == null && Desde <= dia && dia <= Hasta;
}

public static class MotivosReduccion
{
    public const string Lactancia = "LACTANCIA";
}

/// <summary>
/// Reloj donde una persona tiene que fichar. El enrolamiento (cara o huella) se hace a mano en el reloj con el
/// numero de reloj de la persona: queda pendiente hasta que llega su primera fichada en ese reloj, o hasta que
/// alguien lo marca como hecho. Este sistema no escribe nada en el reloj.
/// </summary>
public class EmpleadoReloj
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public DateTime PedidoEn { get; set; }
    public string? PedidoPor { get; set; }
    /// <summary>Cuando quedo enrolado: la hora de su primera fichada en ese reloj, o cuando se marco a mano.</summary>
    public DateTime? EnroladoEn { get; set; }
    /// <summary>Quien lo marco como enrolado a mano (vacio = se confirmo con la primera fichada).</summary>
    public string? MarcadoPor { get; set; }
}

/// <summary>
/// Plantilla biometrica (cara o huella), tarjeta de proximidad o clave (PIN) de un empleado, guardada en Asis para no depender de Cronos ni de un reloj: sirve
/// para volver a enrolar a una persona si un reloj se cambia o se borra. Datos son los valores enteros de la plantilla tal
/// como los maneja el SDK del reloj (int32 en orden little-endian). Dato sensible: no se muestra en el panel.
/// </summary>
public class PlantillaBiometrica
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    /// <summary>Ver <see cref="TipoPlantilla"/>.</summary>
    public required string Tipo { get; set; }
    /// <summary>Huella: numero de dedo (0 a 9). Cara y tarjeta: 0.</summary>
    public int Indice { get; set; }
    public required byte[] Datos { get; set; }
    /// <summary>De donde se copio: CRONOS o el nombre del reloj.</summary>
    public required string Origen { get; set; }
    /// <summary>md5 del texto en Cronos: si no cambio, no se vuelve a traer.</summary>
    public string? HashOrigen { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

/// <summary>Foto del empleado (para la ficha y la lista). Aparte, para no traerla cada vez que se lee el empleado.</summary>
public class EmpleadoFoto
{
    public int EmpleadoId { get; set; }
    public required byte[] Contenido { get; set; }
    public required string Tipo { get; set; }
}

public static class TipoPlantilla
{
    public const string Cara = "CARA";
    public const string Huella = "HUELLA";
    /// <summary>
    /// Tarjeta de proximidad: Datos es el numero de la tarjeta (int32), Indice 0. Si se cambio desde Asis, Origen es
    /// <see cref="OrigenAsis"/> y Cronos ya no la pisa; si se le quito la tarjeta desde Asis, Datos queda vacio.
    /// </summary>
    public const string Tarjeta = "TARJETA";
    public const string OrigenAsis = "ASIS";
    /// <summary>Clave numerica (PIN) para fichar: Datos es el texto cifrado con Proteccion (UTF-8), sin hash de origen.</summary>
    public const string Clave = "CLAVE";
}

/// <summary>Seccion de la planta (agrupacion1 de Cronos). Base de los permisos de los encargados.</summary>
public class Seccion
{
    public int Id { get; set; }
    public required string Codigo { get; set; }
    public required string Descripcion { get; set; }
    /// <summary>Seccion usada para personal dado de baja (en Cronos: BAJAS). Sus empleados no cuentan como activos.</summary>
    public bool EsBaja { get; set; }
    public int? CronosId { get; set; }
    /// <summary>Si es false, el sector se maneja en este sistema y Cronos ya no lo modifica.</summary>
    public bool SincronizaCronos { get; set; } = true;
    /// <summary>
    /// Otras formas de escribirlo, separadas por coma ("Acoyte, Acoyte CABA"): las importaciones de planillas
    /// reconocen el sector por su nombre, su codigo o cualquiera de estos.
    /// </summary>
    public string? OtrosNombres { get; set; }
    /// <summary>
    /// A que asignacion pertenece (Central, Sucursales...). Puede haber sectores con el mismo nombre en distintas
    /// asignaciones (Marketing de central y de sucursales). Null = de todas (los que trae Cronos hasta que se les asigne una).
    /// </summary>
    public int? AsignacionId { get; set; }
    public Asignacion? Asignacion { get; set; }
    /// <summary>
    /// Desde cuando la gente de este sector ficha en Asis (sucursales que se van habilitando). Null = todavia no: las altas
    /// entran como "No ficha". Con fecha, las altas entran fichando, con <see cref="HorarioId"/> y el sabado ingles indicado.
    /// </summary>
    public DateOnly? FichaDesde { get; set; }
    /// <summary>Horario de la gente del sector (el habitual de las altas).</summary>
    public int? HorarioId { get; set; }
    public Horario? Horario { get; set; }
    /// <summary>Las altas del sector tienen sabado ingles (extras del sabado desde las 13 al 100).</summary>
    public bool SabadoIngles { get; set; }
    /// <summary>Sus turnos largos son normales (choferes que salen de viaje): no se marcan "Turno muy largo: revisar".</summary>
    public bool SinAvisoTurnoLargo { get; set; }

    /// <summary>Nombre comparable: sin tildes, en minusculas y sin signos ("Mega Neuquén (3)" -> "mega neuquen 3").</summary>
    public static string Clave(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var ch in texto.Normalize(System.Text.NormalizationForm.FormD))
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Todas las formas en que se lo reconoce: nombre, codigo y otros nombres.</summary>
    public IEnumerable<string> Claves() =>
        new[] { Descripcion, Codigo }.Concat((OtrosNombres ?? "").Split(',', ';')).Select(Clave).Where(c => c.Length > 0).Distinct();
}

public static class EstadoImportacion
{
    public const string EnCurso = "EN_CURSO";
    public const string Ok = "OK";
    public const string Error = "ERROR";
}

/// <summary>Cada archivo CSV procesado. El SHA-256 evita reprocesar el mismo archivo.</summary>
public class Importacion
{
    public long Id { get; set; }
    public required string ArchivoNombre { get; set; }
    public required string ArchivoSha256 { get; set; }
    public int? RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public int FilasLeidas { get; set; }
    public int FilasNuevas { get; set; }
    public int FilasExistentes { get; set; }
    public int FilasRechazadas { get; set; }
    public required string Estado { get; set; }
    public string? Mensaje { get; set; }
    public DateTime IniciadaEn { get; set; }
    public DateTime? FinalizadaEn { get; set; }
}

/// <summary>
/// Fichada tal como la entrega el reloj. Inmutable: la base rechaza UPDATE y DELETE.
/// Clave natural: reloj + usuario + fecha/hora + modo, para no duplicar entre descargas.
/// </summary>
public class FichadaOriginal
{
    public long Id { get; set; }
    public int RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    public int UsuarioIdRaw { get; set; }
    /// <summary>Hora local del reloj, sin zona horaria (timestamp without time zone).</summary>
    public DateTime FechaHora { get; set; }
    public int ModoVerificacionRaw { get; set; }
    public int TmachineRaw { get; set; }
    public int EmachineRaw { get; set; }
    /// <summary>Primera importacion en la que aparecio la fichada.</summary>
    public long ImportacionId { get; set; }
    public Importacion? Importacion { get; set; }
    public DateTime RegistradaEn { get; set; }
}

/// <summary>Lineas del CSV que no pudieron cargarse (fecha invalida, formato). Se guardan textuales.</summary>
public class FichadaRechazada
{
    public long Id { get; set; }
    public long ImportacionId { get; set; }
    public Importacion? Importacion { get; set; }
    public int NumeroLinea { get; set; }
    public required string Linea { get; set; }
    public required string Motivo { get; set; }
}

/// <summary>Vista v_fichadas: fichadas originales con el empleado relacionado (si existe).</summary>
public class FichadaEmpleado
{
    public long FichadaId { get; set; }
    public int RelojId { get; set; }
    public int UsuarioIdRaw { get; set; }
    public DateTime FechaHora { get; set; }
    public DateOnly Fecha { get; set; }
    public int ModoVerificacionRaw { get; set; }
    public int? EmpleadoId { get; set; }
    public string? Apellido { get; set; }
    public string? Nombre { get; set; }
}

/// <summary>
/// Copia del historial de fichadas de Cronos (tabla fichadas). A diferencia de fichadas_originales,
/// puede incluir correcciones manuales hechas en Cronos, por eso se guarda aparte.
/// </summary>
public class FichadaCronos
{
    /// <summary>fichadas.idfichada de Cronos.</summary>
    public long CronosId { get; set; }
    public int? RelojId { get; set; }
    public Reloj? Reloj { get; set; }
    /// <summary>fichada_numero: el mismo numero de reloj que usuario_id_raw / per_numero.</summary>
    public int NumeroReloj { get; set; }
    public int? CronosIdPersona { get; set; }
    /// <summary>Cronos guarda la hora al minuto, sin segundos.</summary>
    public DateTime FechaHora { get; set; }
    /// <summary>fichada_evento: el mismo dato que modo_verificacion_raw del lector.</summary>
    public int? Evento { get; set; }
    /// <summary>La fila ya no existe en Cronos (solo se detecta con la sincronizacion completa).</summary>
    public bool BorradaEnCronos { get; set; }
    public DateTime ImportadaEn { get; set; }
    public DateTime ActualizadaEn { get; set; }
}

/// <summary>Vista v_fichadas_unificadas: fichadas del reloj + historial de Cronos que el reloj no tiene.</summary>
public class FichadaUnificada
{
    public required string Origen { get; set; }
    public long OrigenId { get; set; }
    public int? RelojId { get; set; }
    public int NumeroReloj { get; set; }
    public DateTime FechaHora { get; set; }
    public DateOnly Fecha { get; set; }
    public int? Evento { get; set; }
    public int? EmpleadoId { get; set; }
}

/// <summary>
/// Asignacion de un legajo: a que parte de la empresa pertenece (Central, Locales...). La lista se administra en
/// Configuracion y puede crecer. Una asignacion en uso no se borra: se desactiva.
/// </summary>
public class Asignacion
{
    public int Id { get; set; }
    public required string Nombre { get; set; }
    public bool Activa { get; set; } = true;
    /// <summary>
    /// Dia del mes en que empieza su periodo de liquidacion (Central el 28, Sucursales el 1: mes calendario). Null = el de la
    /// configuracion general.
    /// </summary>
    public int? InicioPeriodo { get; set; }
}

/// <summary>
/// En que asignacion (Central, Sucursales...) estuvo una persona y desde cuando. Una fichada es de la persona que tiene ese
/// numero y que en la fecha de la fichada estaba en la asignacion del reloj: asi un traslado no le saca las fichadas viejas,
/// y un numero reusado no hereda las de otro. Empleado.AsignacionId es la del periodo abierto. El primer periodo de quienes
/// ya estaban cuando se creo el historial arranca en 1900 (vale para todo su pasado).
/// </summary>
public class EmpleadoAsignacion
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int AsignacionId { get; set; }
    public Asignacion? Asignacion { get; set; }
    public DateOnly Desde { get; set; }
    /// <summary>Ultimo dia en esa asignacion; null = la actual.</summary>
    public DateOnly? Hasta { get; set; }
    public string? Usuario { get; set; }
    public DateTime CreadoEn { get; set; }
    public string? Observacion { get; set; }

    public static readonly DateOnly Siempre = new(1900, 1, 1);
}

/// <summary>Por que sectores fue pasando la persona y en que fechas. Empleado.SeccionId es el del periodo abierto.</summary>
public class EmpleadoSector
{
    public int Id { get; set; }
    public int EmpleadoId { get; set; }
    public Empleado? Empleado { get; set; }
    public int SeccionId { get; set; }
    public Seccion? Seccion { get; set; }
    /// <summary><see cref="EmpleadoAsignacion.Siempre"/> si no se sabe desde cuando (el sector que tenia antes del primer cambio).</summary>
    public DateOnly Desde { get; set; }
    /// <summary>Ultimo dia en ese sector; null = el actual.</summary>
    public DateOnly? Hasta { get; set; }
    public string? Usuario { get; set; }
    public DateTime CreadoEn { get; set; }
    public string? Observacion { get; set; }
}
