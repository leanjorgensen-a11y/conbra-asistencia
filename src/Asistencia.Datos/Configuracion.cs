using System.Globalization;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Asistencia.Datos;

/// <summary>Valores de configuracion con sus valores por defecto (si nunca se cambiaron).</summary>
public sealed record ValoresConfiguracion
{
    // Marca (producto "marca blanca")
    public string NombreProducto { get; init; } = "Control de Asistencia";
    public string NombreEmpresa { get; init; } = "";
    public string ColorPrincipal { get; init; } = "#4338ca";
    public string? LogoTipo { get; init; }
    public string? LogoBase64 { get; init; }
    /// <summary>Imagen institucional (foto de la empresa): encabezado del inicio.</summary>
    public string? ImagenTipo { get; init; }
    public string? ImagenBase64 { get; init; }
    /// <summary>Foto de fondo de la pantalla de ingreso; sin ella se usa la de fabrica (wwwroot/img/ingreso.jpg).</summary>
    public string? PortadaTipo { get; init; }
    public string? PortadaBase64 { get; init; }

    // Reglas
    public int MinutosDuplicado { get; init; } = 5;
    public TimeSpan AlmuerzoDesde { get; init; } = new(11, 30, 0);
    public TimeSpan AlmuerzoHasta { get; init; } = new(14, 30, 0);
    public int AlmuerzoMaxMinutos { get; init; } = 90;
    public int HorasRelojSinDatos { get; init; } = 48;
    /// <summary>Inhabilitar en los relojes las credenciales de las personas dadas de baja (y habilitarlas si se reactivan).</summary>
    public bool BloqueoPorBaja { get; init; }
    public int MesesSinActividad { get; init; } = 6;
    /// <summary>Posibles bajas: dias habiles seguidos sin fichar y sin una novedad que lo justifique.</summary>
    public int DiasPosibleBaja { get; init; } = 5;
    /// <summary>Contratos: dias de aviso antes de vencer (y para plazo fijo), evaluacion de desempeño y periodo de prueba.</summary>
    public int ContratosAvisoDias { get; init; } = 25;
    public int ContratosAvisoPlazoFijoDias { get; init; } = 25;
    public int ContratosEvaluacionDias { get; init; } = 90;
    public int ContratosPruebaDias { get; init; } = 180;
    public bool ContratosEvaluarIndeterminados { get; init; }
    public Calculo.ReglasContratos ReglasContratos => new(ContratosAvisoDias, ContratosAvisoPlazoFijoDias, ContratosEvaluacionDias, ContratosPruebaDias, ContratosEvaluarIndeterminados);
    public int MaxHorasTurno { get; init; } = 16;
    public int HorasEntreJornadas { get; init; } = 6;
    public int HorasTurnoLargo { get; init; } = 13;
    /// <summary>Minutos despues de la hora de entrada (fija o habitual) para que "Todavia no fichó" se marque.</summary>
    public int ToleranciaEntradaMinutos { get; init; } = 15;
    /// <summary>Desde que dia corre el saldo de horas (banco de horas: la deuda se descuenta de las extras). Null = no se usa.</summary>
    public DateOnly? SaldoHorasDesde { get; init; } = new DateOnly(2026, 10, 1);
    /// <summary>Un faltante diario menor a esto no es deuda (llegar 2 minutos tarde no come extras).</summary>
    public int ToleranciaFaltanteMinutos { get; init; } = 5;
    /// <summary>Lo que falta en el dia se descuenta redondeado hacia arriba a esta unidad (como Cronos, hDsto: medias horas).</summary>
    public int UnidadDeudaMinutos { get; init; } = 30;
    /// <summary>Dia del mes en que empieza cada periodo de liquidacion (28: del 28 al 27 del mes siguiente; 1: el mes calendario).</summary>
    public int InicioPeriodoLiquidacion { get; init; } = 28;
    /// <summary>Un unico tramo mas corto que esto se marca incompleto (fichó dos veces la entrada o la salida).</summary>
    public int TramoMinimoMinutos { get; init; } = Calculo.DiaFichado.TramoMinimoPorDefecto;
    /// <summary>Una jornada que termina al dia siguiente desde esta hora es de turno noche (la de tarde termina a las 00:00).</summary>
    public TimeSpan FinTurnoNoche { get; init; } = new(3, 0, 0);
    /// <summary>Siglas que quedan en mayusculas al mostrar los motivos ("CM X 48 HS" -> "CM x 48 HS"), separadas por coma.</summary>
    public string SiglasMotivos { get; init; } = "ART, CM, HS, CONBRA, DNI";

    // Calculo de horas extras (valores de Cronos: cfgasistencia)
    /// <summary>Extras del dia por debajo de este minimo no se pagan.</summary>
    public int ExtrasMinimoMinutos { get; init; } = 30;
    /// <summary>Tope diario de extras; 0 = sin tope.</summary>
    public int ExtrasMaximoHoras { get; init; }
    /// <summary>Sabado ingles: desde esta hora del sabado (y todo el domingo) las extras van al concepto indicado.</summary>
    public TimeSpan SabadoInglesDesde { get; init; } = new(13, 0, 0);
    public string SabadoInglesConcepto { get; init; } = "hEx100";
    /// <summary>Domingo siempre al 100: tambien las horas normales del domingo van al concepto del sabado ingles.</summary>
    public bool DomingoAl100 { get; init; } = true;
    /// <summary>Sabado ingles: desde esa hora del sabado va todo al 100, tambien las normales (como Cronos).</summary>
    public bool SabadoInglesTodoAl100 { get; init; } = true;
    /// <summary>
    /// Descanso incluido en los horarios fijos que no definen pausa: en 7 a 15 con 30 min hay que trabajar 7:30.
    /// Un descanso mas largo se compensa quedandose despues, antes de contar extras.
    /// </summary>
    public int DescansoIncluidoMinutos { get; init; } = 30;
    /// <summary>El descanso incluido solo va en jornadas de mas de estas horas (un sabado de 8 a 12 son 4 horas de trabajo).</summary>
    public int HorasJornadaConDescanso { get; init; } = 6;
    /// <summary>Lactancia: minutos menos por cada 8 horas de jornada (proporcional: 60 → en 4 horas, 30).</summary>
    public int LactanciaMinutosPorJornada { get; init; } = 60;
    /// <summary>Lactancia: cuanto dura (lo que se propone al cargarla), en meses.</summary>
    public int LactanciaMeses { get; init; } = 12;
    /// <summary>
    /// Concepto con que se paga lo trabajado en un dia sin horario (por ejemplo, el sabado de alguien de lunes a
    /// viernes): al 50, y con el sabado ingles al 100 desde las 13 y el domingo. NINGUNO = queda para revisar.
    /// </summary>
    public string ConceptoDiaSinHorario { get; init; } = "hEx50";
    public const string SinConcepto = "NINGUNO";
    /// <summary>
    /// Horas nocturnas (plus): lo trabajado en esta franja se informa aparte, ademas de las normales y extras.
    /// Cada horario puede usar esta franja, una propia o no calcularlas. Por dia se redondea hacia abajo a la unidad
    /// (60 = horas completas, como se cuentan hoy a mano), salvo que falten como mucho los minutos de tolerancia.
    /// </summary>
    public TimeSpan NocturnasDesde { get; init; } = new(21, 0, 0);
    public TimeSpan NocturnasHasta { get; init; } = new(5, 0, 0);
    public int NocturnasUnidadMinutos { get; init; } = 60;
    public int NocturnasToleranciaMinutos { get; init; }

    // Correo (para enviar informes)
    public string? SmtpServidor { get; init; }
    public int SmtpPuerto { get; init; } = 587;
    /// <summary>NINGUNA, STARTTLS o SSL.</summary>
    public string SmtpSeguridad { get; init; } = "STARTTLS";
    public string? SmtpUsuario { get; init; }
    /// <summary>Clave cifrada con Proteccion.</summary>
    public string? SmtpClaveCifrada { get; init; }
    public string? CorreoRemitente { get; init; }

    public bool CorreoConfigurado => !string.IsNullOrWhiteSpace(SmtpServidor) && !string.IsNullOrWhiteSpace(CorreoRemitente);

    public Calculo.ReglasArmado ReglasArmado => new(MinutosDuplicado, MaxHorasTurno * 60, HorasEntreJornadas * 60, TramoMinimoMinutos);
}

/// <summary>Lee y guarda la configuracion (tabla parametros), con cache en memoria.</summary>
public sealed class ConfiguracionSistema(AsistenciaContext db, IMemoryCache cache)
{
    private const string ClaveCache = "configuracion";

    public async Task<ValoresConfiguracion> ObtenerAsync()
    {
        if (cache.TryGetValue(ClaveCache, out ValoresConfiguracion? v) && v != null) return v;
        var p = await db.Parametros.AsNoTracking().ToDictionaryAsync(x => x.Clave, x => x.Valor);
        var d = new ValoresConfiguracion();
        string? T(string k) => p.TryGetValue(k, out var x) && !string.IsNullOrWhiteSpace(x) ? x : null;
        int I(string k, int def) => int.TryParse(T(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : def;
        TimeSpan H(string k, TimeSpan def) => TimeSpan.TryParseExact(T(k), @"hh\:mm", CultureInfo.InvariantCulture, out var t) ? t : def;
        v = new ValoresConfiguracion
        {
            NombreProducto = T(nameof(d.NombreProducto)) ?? d.NombreProducto,
            NombreEmpresa = T(nameof(d.NombreEmpresa)) ?? d.NombreEmpresa,
            ColorPrincipal = T(nameof(d.ColorPrincipal)) ?? d.ColorPrincipal,
            LogoTipo = T(nameof(d.LogoTipo)),
            LogoBase64 = T(nameof(d.LogoBase64)),
            ImagenTipo = T(nameof(d.ImagenTipo)),
            ImagenBase64 = T(nameof(d.ImagenBase64)),
            PortadaTipo = T(nameof(d.PortadaTipo)),
            PortadaBase64 = T(nameof(d.PortadaBase64)),
            MinutosDuplicado = I(nameof(d.MinutosDuplicado), d.MinutosDuplicado),
            AlmuerzoDesde = H(nameof(d.AlmuerzoDesde), d.AlmuerzoDesde),
            AlmuerzoHasta = H(nameof(d.AlmuerzoHasta), d.AlmuerzoHasta),
            AlmuerzoMaxMinutos = I(nameof(d.AlmuerzoMaxMinutos), d.AlmuerzoMaxMinutos),
            HorasRelojSinDatos = I(nameof(d.HorasRelojSinDatos), d.HorasRelojSinDatos),
            BloqueoPorBaja = T(nameof(d.BloqueoPorBaja)) == "S",
            MesesSinActividad = I(nameof(d.MesesSinActividad), d.MesesSinActividad),
            DiasPosibleBaja = I(nameof(d.DiasPosibleBaja), d.DiasPosibleBaja),
            ContratosAvisoDias = I(nameof(d.ContratosAvisoDias), d.ContratosAvisoDias),
            ContratosAvisoPlazoFijoDias = I(nameof(d.ContratosAvisoPlazoFijoDias), d.ContratosAvisoPlazoFijoDias),
            ContratosEvaluacionDias = I(nameof(d.ContratosEvaluacionDias), d.ContratosEvaluacionDias),
            ContratosPruebaDias = I(nameof(d.ContratosPruebaDias), d.ContratosPruebaDias),
            ContratosEvaluarIndeterminados = T(nameof(d.ContratosEvaluarIndeterminados)) == "S",
            MaxHorasTurno = I(nameof(d.MaxHorasTurno), d.MaxHorasTurno),
            HorasEntreJornadas = I(nameof(d.HorasEntreJornadas), d.HorasEntreJornadas),
            HorasTurnoLargo = I(nameof(d.HorasTurnoLargo), d.HorasTurnoLargo),
            ToleranciaEntradaMinutos = I(nameof(d.ToleranciaEntradaMinutos), d.ToleranciaEntradaMinutos),
            SaldoHorasDesde = T(nameof(d.SaldoHorasDesde)) is string sd ? (DateOnly.TryParse(sd, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : null) : d.SaldoHorasDesde,
            ToleranciaFaltanteMinutos = I(nameof(d.ToleranciaFaltanteMinutos), d.ToleranciaFaltanteMinutos),
            UnidadDeudaMinutos = I(nameof(d.UnidadDeudaMinutos), d.UnidadDeudaMinutos),
            InicioPeriodoLiquidacion = Math.Clamp(I(nameof(d.InicioPeriodoLiquidacion), d.InicioPeriodoLiquidacion), 1, 28),
            TramoMinimoMinutos = I(nameof(d.TramoMinimoMinutos), d.TramoMinimoMinutos),
            FinTurnoNoche = H(nameof(d.FinTurnoNoche), d.FinTurnoNoche),
            SiglasMotivos = T(nameof(d.SiglasMotivos)) ?? d.SiglasMotivos,
            HorasJornadaConDescanso = I(nameof(d.HorasJornadaConDescanso), d.HorasJornadaConDescanso),
            LactanciaMinutosPorJornada = Math.Clamp(I(nameof(d.LactanciaMinutosPorJornada), d.LactanciaMinutosPorJornada), 0, 240),
            LactanciaMeses = Math.Clamp(I(nameof(d.LactanciaMeses), d.LactanciaMeses), 1, 36),
            ExtrasMinimoMinutos = I(nameof(d.ExtrasMinimoMinutos), d.ExtrasMinimoMinutos),
            ExtrasMaximoHoras = I(nameof(d.ExtrasMaximoHoras), d.ExtrasMaximoHoras),
            SabadoInglesDesde = H(nameof(d.SabadoInglesDesde), d.SabadoInglesDesde),
            SabadoInglesConcepto = T(nameof(d.SabadoInglesConcepto)) ?? d.SabadoInglesConcepto,
            DomingoAl100 = T(nameof(d.DomingoAl100)) is string dom ? dom == "S" : d.DomingoAl100,
            SabadoInglesTodoAl100 = T(nameof(d.SabadoInglesTodoAl100)) is string sab ? sab == "S" : d.SabadoInglesTodoAl100,
            DescansoIncluidoMinutos = I(nameof(d.DescansoIncluidoMinutos), d.DescansoIncluidoMinutos),
            ConceptoDiaSinHorario = T(nameof(d.ConceptoDiaSinHorario)) ?? d.ConceptoDiaSinHorario,
            NocturnasDesde = H(nameof(d.NocturnasDesde), d.NocturnasDesde),
            NocturnasHasta = H(nameof(d.NocturnasHasta), d.NocturnasHasta),
            NocturnasUnidadMinutos = I(nameof(d.NocturnasUnidadMinutos), d.NocturnasUnidadMinutos),
            NocturnasToleranciaMinutos = I(nameof(d.NocturnasToleranciaMinutos), d.NocturnasToleranciaMinutos),
            SmtpServidor = T(nameof(d.SmtpServidor)),
            SmtpPuerto = I(nameof(d.SmtpPuerto), d.SmtpPuerto),
            SmtpSeguridad = T(nameof(d.SmtpSeguridad)) ?? d.SmtpSeguridad,
            SmtpUsuario = T(nameof(d.SmtpUsuario)),
            SmtpClaveCifrada = T(nameof(d.SmtpClaveCifrada)),
            CorreoRemitente = T(nameof(d.CorreoRemitente)),
        };
        Textos.Siglas = Textos.LeerSiglas(v.SiglasMotivos);
        cache.Set(ClaveCache, v, TimeSpan.FromMinutes(5));
        return v;
    }

    public async Task GuardarAsync(IReadOnlyDictionary<string, string?> valores, string usuario)
    {
        var existentes = await db.Parametros.ToDictionaryAsync(x => x.Clave);
        foreach (var (clave, valor) in valores)
        {
            if (!existentes.TryGetValue(clave, out var p))
            {
                p = new Parametro { Clave = clave };
                db.Parametros.Add(p);
            }
            p.Valor = valor;
            p.ActualizadoEn = DateTime.UtcNow;
            p.ActualizadoPor = usuario;
        }
        await db.SaveChangesAsync();
        cache.Remove(ClaveCache);
    }

    public static string Hora(TimeSpan t) => t.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
}

/// <summary>Textos que se muestran segun la configuracion (las siglas de los motivos): se actualiza al leer la configuracion.</summary>
public static class Textos
{
    public static IReadOnlySet<string> Siglas { get; set; } = LeerSiglas(new ValoresConfiguracion().SiglasMotivos);

    public static HashSet<string> LeerSiglas(string? texto) =>
        (texto ?? "").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToUpperInvariant()).ToHashSet();
}
