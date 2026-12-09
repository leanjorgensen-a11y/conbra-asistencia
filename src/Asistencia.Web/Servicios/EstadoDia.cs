using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

public enum TipoEstado { Ok, Trabajando, Incompleto, TurnoLargo, SinJustificar, NoVino, TodaviaNo, EntraMasTarde, SinDatosReloj, FichoConNovedad, Justificado, Feriado, Franco, NoCorresponde, Futuro }

/// <summary>Reglas configurables que afectan el estado de un dia (Configuracion > Reglas).</summary>
/// <param name="MotivosConTope">Motivos que cubren hasta cierta cantidad de horas (<see cref="Justificacion.HorasQueCubre"/>).</param>
public sealed record ReglasDia(TimeSpan AlmuerzoDesde, TimeSpan AlmuerzoHasta, int AlmuerzoMaxMinutos, int MinutosTurnoLargo = 13 * 60, int ToleranciaEntradaMinutos = 15,
    IReadOnlySet<int>? MotivosConTope = null)
{
    public static readonly ReglasDia PorDefecto = new(new(11, 30, 0), new(14, 30, 0), 90);
}

/// <summary>
/// A que hora tendria que entrar hoy. Fija: la del horario (7 a 15) o el tope de entrada de un flexible.
/// Si no: la hora a la que entro el ultimo dia que trabajo (los flexibles no tienen hora y rotan de turno).
/// </summary>
public sealed record EntradaEsperada(DateTime Hora, bool Fija);

/// <summary>Hora propuesta para completar una fichada que falta ("15:00, hora de salida del horario").</summary>
public sealed record Sugerencia(DateTime FechaHora, string Texto);

public sealed record FilaDia(Empleado Empleado, DateOnly Fecha, DiaFichado? Dia, string? Horario, bool Laborable,
    string? Justificacion, string? Feriado, bool RelojSinDatos = false, ReglasDia? Reglas = null, Jornada? Jornada = null,
    Horario? HorarioDelDia = null, int? NovedadId = null, EntradaEsperada? Esperada = null, DateTime? Ahora = null, int? RelojHabitual = null,
    int? HorasJustificacion = null, string? Reduccion = null)
{
    /// <summary>
    /// La novedad del dia es de un motivo con tope de horas (consulta familiar: 4): cubre esas horas, no el dia entero. Lo que
    /// falta para la jornada sigue siendo deuda, y si ficho no es una incongruencia.
    /// </summary>
    public bool JustificacionConTope => Justificacion != null && HorasJustificacion != null;

    /// <summary>Salidas durante el dia que hay que justificar (las mismas que dan "Salida sin justificar").</summary>
    public IReadOnlyList<Intervalo> SalidasSinJustificar =>
        Dia?.Intervalos.Where(i => (!i.Justificado && i.Minutos >= 15 && !EsAlmuerzo(i) && HorarioDelDia?.SalidasLibres != true) || CubiertaEnParte(i)).ToList() ?? [];

    /// <summary>
    /// Minutos justificados del dia, que no son deuda: las salidas justificadas (las de motivos con tope, solo hasta el tope), lo
    /// justificado antes de entrar o despues de irse, y una novedad del dia con tope (consulta familiar: 4 h).
    /// </summary>
    public int MinutosJustificados
    {
        get
        {
            int delDia = JustificacionConTope ? HorasJustificacion!.Value * 60 : 0;
            if (Dia == null) return delDia;
            int enSalidas = Dia.Intervalos.Where(i => i.Justificado).Sum(i => CubiertaEnParte(i) ? i.Minutos - i.MinutosSinCubrir : i.Minutos);
            int fuera = (Dia.Fuera ?? []).Sum(n => (int)(n.Hasta - n.Desde).TotalMinutes);
            return delDia + enSalidas + fuera;
        }
    }

    /// <summary>
    /// Justificada con un motivo con tope de horas (consulta familiar: 4 h) y le quedan 15 minutos o mas sin cubrir: lo que sigue
    /// hay que justificarlo aparte. Con los demas motivos, cualquier novedad cubre la salida entera.
    /// </summary>
    public bool CubiertaEnParte(Intervalo i) =>
        i.Justificado && Reglas?.MotivosConTope is { Count: > 0 } tope && i.Novedades.All(n => tope.Contains(n.JustificacionId)) && i.MinutosSinCubrir >= 15;

    /// <summary>
    /// Para la primera fichada que falta, horas probables segun el horario: la hora fija de entrada o de
    /// salida, o en un flexible, la cantidad de horas normales desde la otra fichada.
    /// </summary>
    public IReadOnlyList<Sugerencia> Sugerencias
    {
        get
        {
            var t = Dia?.Tramos.FirstOrDefault(x => !x.Completo);
            var j = Jornada;
            if (t == null || j == null) return [];
            var dia = Fecha.ToDateTime(TimeOnly.MinValue);
            var lista = new List<Sugerencia>();
            if (t.Entrada is { } e)
            {
                int? salida = j.Salida2 ?? j.Salida1;
                if (salida != null && dia.AddMinutes(salida.Value) > e.FechaHora) lista.Add(new(dia.AddMinutes(salida.Value), "hora de salida del horario"));
                if (j.Entrada1 == null && j.Cantidad1 is > 0 and var c) lista.Add(new(e.FechaHora.AddMinutes(c), $"{TextoHorario.Duracion(c)} después de la entrada"));
            }
            else if (t.Salida is { } s)
            {
                if (j.Entrada1 != null && dia.AddMinutes(j.Entrada1.Value) < s.FechaHora) lista.Add(new(dia.AddMinutes(j.Entrada1.Value), "hora de entrada del horario"));
                if (j.Entrada1 == null && j.Cantidad1 is > 0 and var c) lista.Add(new(s.FechaHora.AddMinutes(-c), $"{TextoHorario.Duracion(c)} antes de la salida"));
            }
            return lista;
        }
    }

    private static DateTime Minuto(DateTime d) => new(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0);

    /// <summary>
    /// Se retiro antes de la hora de salida del horario (o llego despues de la de entrada) y no esta justificado: para cargar la
    /// consulta o el tramite con un clic. Sin hora fija en el horario, el "hasta" de un retiro queda vacio (lo completa el tope del motivo).
    /// </summary>
    public IReadOnlyList<(DateTime Desde, DateTime? Hasta, string Texto)> Bordes
    {
        get
        {
            if (Dia is not { Tramos.Count: > 0 } d || d.Incompleto) return [];
            var margen = (Reglas ?? ReglasDia.PorDefecto).ToleranciaEntradaMinutos;
            var dia = Fecha.ToDateTime(TimeOnly.MinValue);
            var fuera = d.Fuera ?? [];
            var lista = new List<(DateTime, DateTime?, string)>();
            var entrada = d.Tramos[0].Entrada!.FechaHora;
            if (Jornada?.Entrada1 is int e1 && dia.AddMinutes(e1) is var debia && entrada > debia.AddMinutes(margen)
                && !fuera.Any(n => n.Hasta >= entrada.AddMinutes(-margen)))
                lista.Add((Minuto(debia), Minuto(entrada), $"llegó a las {entrada:HH:mm}"));
            var salida = d.Tramos[^1].Salida!.FechaHora;
            int? s = Jornada?.Salida2 ?? Jornada?.Salida1;
            if ((s == null || salida < dia.AddMinutes(s.Value).AddMinutes(-margen)) && !fuera.Any(n => n.Desde <= salida.AddMinutes(margen)))
                lista.Add((Minuto(salida), s is int x ? dia.AddMinutes(x) : null, $"se retiró a las {salida:HH:mm}"));
            return lista;
        }
    }

    /// <summary>Datos para la ventana de carga (atributo data-ayuda del boton "+ Cargar").</summary>
    public string AyudaCarga() => System.Text.Json.JsonSerializer.Serialize(new
    {
        // De una salida cubierta en parte se propone lo que falta: desde donde termina lo justificado.
        salidas = SalidasSinJustificar.Select(i => (Desde: i.Justificado ? i.CubiertaHasta : i.Desde, i.Hasta))
            .Select(i => new { f = i.Desde.ToString("yyyy-MM-dd"), d = i.Desde.ToString("HH:mm"), h = i.Hasta.ToString("HH:mm"), m = (int)(Minuto(i.Hasta) - Minuto(i.Desde)).TotalMinutes }),
        sugerencias = Sugerencias.Select(x => new { f = x.FechaHora.ToString("yyyy-MM-dd"), h = x.FechaHora.ToString("HH:mm"), t = x.Texto }),
        falta = Dia?.Tramos.FirstOrDefault(x => !x.Completo) is { } tr ? (tr.Entrada == null ? "entrada" : "salida") : null,
        bordes = Bordes.Select(b => new { f = b.Desde.ToString("yyyy-MM-dd"), d = b.Desde.ToString("HH:mm"), h = b.Hasta?.ToString("HH:mm") ?? "", t = b.Texto }),
    });

    private bool EsHoy => Fecha == DateOnly.FromDateTime(DateTime.Today);

    public TipoEstado Estado =>
        Dia == null
            ? Empleado.FechaAlta > Fecha || Empleado.FechaBaja < Fecha ? TipoEstado.NoCorresponde
            : Justificacion != null ? TipoEstado.Justificado
            : Feriado != null ? TipoEstado.Feriado
            : !Laborable ? TipoEstado.Franco
            : Fecha > DateOnly.FromDateTime(DateTime.Today) ? TipoEstado.Futuro // todavia no llego: se ven las novedades cargadas
            : RelojSinDatos ? TipoEstado.SinDatosReloj
            : EsHoy ? (YaDeberiaEstar ? TipoEstado.TodaviaNo : TipoEstado.EntraMasTarde) : TipoEstado.NoVino
        // Con una novedad (vacaciones, certificado...) el dia queda cubierto: si igual ficho un dia completo, se avisa.
        : Justificacion != null ? (JustificacionConTope || Dia.Incompleto || Dia.MinutosTrabajados == 0 ? TipoEstado.Justificado : TipoEstado.FichoConNovedad)
        : Dia.Incompleto ? (EsHoy && Dia.Tramos[^1].Salida == null && Dia.Tramos.Take(Dia.Tramos.Count - 1).All(t => t.Completo) ? TipoEstado.Trabajando : TipoEstado.Incompleto)
        : Dia.MinutosTramoMasLargo > (Reglas ?? ReglasDia.PorDefecto).MinutosTurnoLargo ? TipoEstado.TurnoLargo
        : SalidasSinJustificar.Count > 0 ? TipoEstado.SinJustificar
        : TipoEstado.Ok;

    /// <summary>Hoy, sin fichadas: si ya paso su hora de entrada mas la tolerancia. Sin hora conocida, si.</summary>
    private bool YaDeberiaEstar =>
        Esperada == null || (Ahora ?? DateTime.Now) >= Esperada.Hora.AddMinutes((Reglas ?? ReglasDia.PorDefecto).ToleranciaEntradaMinutos);

    /// <summary>Orden de "Todavía no fichó": primero los de hora fija (seguro que faltan), despues por hora habitual y al final sin dato.</summary>
    public (int, DateTime) Prioridad => Esperada == null ? (2, DateTime.MaxValue) : (Esperada.Fija ? 0 : 1, Esperada.Hora);

    public string Texto => Estado switch
    {
        TipoEstado.TodaviaNo when Esperada is { Fija: true } e => $"No fichó: entra a las {e.Hora:HH:mm}",
        TipoEstado.TodaviaNo when Esperada is { } e => $"Todavía no fichó (suele entrar {e.Hora:HH:mm})",
        TipoEstado.EntraMasTarde when Esperada is { Fija: true } e => $"Entra a las {e.Hora:HH:mm}",
        TipoEstado.EntraMasTarde when Esperada is { } e => $"Entra más tarde (suele entrar {e.Hora:HH:mm})",
        TipoEstado.Justificado => Justificacion! + (HorasJustificacion is int hj ? $" (cubre {hj} h)" : ""),
        TipoEstado.FichoConNovedad => $"Fichó estando con {Justificacion}",
        TipoEstado.Feriado => "Feriado: " + Feriado,
        var e => Etiqueta(e),
    };

    public string Css => Estado == TipoEstado.TodaviaNo && Esperada is { Fija: true } ? "problema" : Clase(Estado);

    public static string Etiqueta(TipoEstado e) => e switch
    {
        TipoEstado.Ok => "Completo",
        TipoEstado.Trabajando => "Está trabajando",
        TipoEstado.Incompleto => "Le falta una fichada",
        TipoEstado.TurnoLargo => "Turno muy largo: revisar",
        TipoEstado.SinJustificar => "Salida sin justificar",
        TipoEstado.NoVino => "No vino",
        TipoEstado.TodaviaNo => "Todavía no fichó",
        TipoEstado.EntraMasTarde => "Entra más tarde",
        TipoEstado.Justificado => "Con novedad",
        TipoEstado.FichoConNovedad => "Fichó con novedad cargada",
        TipoEstado.Feriado => "Feriado",
        TipoEstado.Franco => "No le toca trabajar",
        TipoEstado.SinDatosReloj => "Su reloj no envió datos",
        TipoEstado.NoCorresponde => "No trabajaba en esa fecha",
        TipoEstado.Futuro => "—",
        _ => e.ToString(),
    };

    public static string Clase(TipoEstado e) => e switch
    {
        TipoEstado.Ok or TipoEstado.Trabajando => "ok",
        TipoEstado.Incompleto or TipoEstado.NoVino => "problema",
        TipoEstado.SinJustificar or TipoEstado.TodaviaNo or TipoEstado.SinDatosReloj or TipoEstado.TurnoLargo or TipoEstado.FichoConNovedad => "atencion",
        _ => "info",
    };

    public static string Icono(TipoEstado e) => Clase(e) switch
    {
        "ok" => "ok",
        "problema" => "falta",
        "atencion" => "alerta",
        _ => "info",
    };

    /// <summary>Requiere que alguien lo mire: falta una fichada, no vino o salio sin justificar.</summary>
    public bool EsProblema => Estado is TipoEstado.Incompleto or TipoEstado.NoVino or TipoEstado.SinJustificar or TipoEstado.TurnoLargo;

    // Una salida corta que empieza en la franja del almuerzo no se marca como salida sin justificar.
    private bool EsAlmuerzo(Intervalo i)
    {
        var r = Reglas ?? ReglasDia.PorDefecto;
        return i.Minutos <= r.AlmuerzoMaxMinutos && i.Desde.TimeOfDay >= r.AlmuerzoDesde && i.Desde.TimeOfDay <= r.AlmuerzoHasta;
    }
}

/// <summary>Arma el estado de cada empleado para un rango de fechas: fichadas, justificaciones, feriados y francos.</summary>
public sealed class EstadoDia(AsistenciaContext db, ConsultaDias consulta, ResolutorHorarios horarios, ConfiguracionSistema configuracion,
    FeriadosPersona feriadosPersona)
{
    /// <summary>Feriados de cada persona del ultimo <see cref="ArmarAsync"/> (incluye los compensados por persona).</summary>
    public FeriadosPersona.Mapa Feriados { get; private set; } = FeriadosPersona.Mapa.Vacio;

    /// <summary>Nombre de cada reloj, para mostrar donde se hizo cada fichada (se carga en <see cref="ArmarAsync"/>).</summary>
    public IReadOnlyDictionary<int, string> NombresRelojes { get; private set; } = new Dictionary<int, string>();

    public async Task<List<FilaDia>> ArmarAsync(List<Empleado> empleados, DateOnly desde, DateOnly hasta)
    {
        empleados = empleados.Where(e => !e.NoFicha).ToList(); // no usan reloj: no se les controla la asistencia
        var cfg = await configuracion.ObtenerAsync();
        var conTope = (await db.Justificaciones.AsNoTracking().Where(j => j.HorasQueCubre != null).Select(j => j.Id).ToListAsync()).ToHashSet();
        var reglas = new ReglasDia(cfg.AlmuerzoDesde, cfg.AlmuerzoHasta, cfg.AlmuerzoMaxMinutos, cfg.HorasTurnoLargo * 60, cfg.ToleranciaEntradaMinutos, conTope);
        // Sectores donde un turno largo es normal (viajes): sin aviso.
        var reglasSinTope = reglas with { MinutosTurnoLargo = int.MaxValue };
        var sinTope = (await db.Secciones.AsNoTracking().Where(x => x.SinAvisoTurnoLargo).Select(x => x.Id).ToListAsync()).ToHashSet();
        var ids = empleados.Select(e => e.Id).ToList();
        var dias = (await consulta.ArmarAsync(ids, desde, hasta, cfg.ReglasArmado)).ToDictionary(d => (d.EmpleadoId, d.Dia.Fecha));
        await horarios.CargarAsync(ids, desde, hasta, CancellationToken.None);

        Feriados = await feriadosPersona.CargarAsync(ids, desde, hasta);
        var feriados = Feriados;
        var justificaciones = await db.Novedades.AsNoTracking()
            .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Desde <= hasta && n.Hasta >= desde
                        && n.Empleados.Any(e => ids.Contains(e.Id)))
            .Select(n => new
            {
                n.Id, n.Desde, n.Hasta, n.DiasSemana,
                Texto = Capitalizar(n.Justificacion != null ? n.Justificacion.Descripcion : n.Descripcion),
                Horas = n.Justificacion != null ? n.Justificacion.HorasQueCubre : null,
                Empleados = n.Empleados.Select(e => e.Id).ToList(),
            })
            .ToListAsync();

        // Reloj habitual de cada empleado (donde mas fichó en las ultimas 3 semanas; si empata o no fichó, en los ultimos
        // 60 dias: asi un cambio de reloj se toma en pocos dias) y dias en que cada reloj envio datos: si su reloj no
        // envio nada ese dia, no se lo marca como ausente.
        var inicioHabitual = desde.AddDays(-60).ToDateTime(TimeOnly.MinValue);
        var inicioReciente = desde.AddDays(-21).ToDateTime(TimeOnly.MinValue);
        var finRango = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var habitual = (await db.FichadasEfectivas.AsNoTracking()
                .Where(f => ids.Contains(f.EmpleadoId) && f.RelojId != null && f.FechaHora >= inicioHabitual && f.FechaHora < finRango)
                .GroupBy(f => new { f.EmpleadoId, f.RelojId })
                .Select(g => new { g.Key.EmpleadoId, g.Key.RelojId, Cantidad = g.Count(), Recientes = g.Count(f => f.FechaHora >= inicioReciente) })
                .ToListAsync())
            .GroupBy(x => x.EmpleadoId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Recientes).ThenByDescending(x => x.Cantidad).First().RelojId!.Value);
        var inicioRango = desde.ToDateTime(TimeOnly.MinValue);
        var relojConDatos = (await db.FichadasEfectivas.AsNoTracking()
                .Where(f => f.RelojId != null && f.FechaHora >= inicioRango && f.FechaHora < finRango)
                .Select(f => new { f.RelojId, Dia = f.FechaHora.Date })
                .Distinct().ToListAsync())
            .Select(x => (x.RelojId!.Value, DateOnly.FromDateTime(x.Dia))).ToHashSet();

        // Reducciones de jornada (lactancia): ese dia la jornada pide menos normales y lo de mas es extra. Conviven con las novedades.
        var reducciones = (await db.EmpleadoReducciones.AsNoTracking()
                .Where(r => ids.Contains(r.EmpleadoId) && r.AnuladaEn == null && r.Desde <= hasta && r.Hasta >= desde).ToListAsync())
            .ToLookup(r => r.EmpleadoId);
        int conceptoNormales = reducciones.Count == 0 ? 0
            : await db.Conceptos.AsNoTracking().Where(c => c.Codigo == "hNor").Select(c => c.Id).FirstOrDefaultAsync();
        Jornada? JornadaDelDia(int empleadoId, DateOnly f, out string? reduccion)
        {
            var j = horarios.Jornada(empleadoId, f);
            reduccion = null;
            if (reducciones[empleadoId].FirstOrDefault(r => r.Vigente(f)) is not { } red) return j;
            var reducida = ReduccionJornada.Aplicar(j, horarios.Horario(empleadoId, f), red.MinutosPorJornada, cfg.DescansoIncluidoMinutos,
                conceptoNormales, cfg.HorasJornadaConDescanso * 60);
            // Lo que pide ese dia con la reduccion, para mostrarlo junto al horario: "Lactancia · debe 7:00".
            int debe = SaldoHoras.Teorico(horarios.Horario(empleadoId, f), reducida, cfg.DescansoIncluidoMinutos, conceptoNormales, cfg.HorasJornadaConDescanso * 60);
            reduccion = Capitalizar(red.Motivo) + (debe > 0 ? $" · debe {debe / 60}:{debe % 60:00}" : "");
            return reducida;
        }

        NombresRelojes = await db.Relojes.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Nombre);
        var filas = new List<FilaDia>();
        foreach (var e in empleados)
            for (var f = desde; f <= hasta; f = f.AddDays(1))
            {
                int dia = ((int)f.DayOfWeek + 6) % 7;
                var jus = justificaciones.LastOrDefault(j => j.Empleados.Contains(e.Id) && j.Desde <= f && j.Hasta >= f && j.DiasSemana[dia] == '1');
                dias.TryGetValue((e.Id, f), out var d);
                bool sinDatos = habitual.TryGetValue(e.Id, out var reloj) && !relojConDatos.Contains((reloj, f));
                var jornada = JornadaDelDia(e.Id, f, out var reduccion);
                filas.Add(new FilaDia(e, f, d?.Dia, horarios.Horario(e.Id, f)?.Descripcion,
                    horarios.Laborable(e.Id, f), jus?.Texto, feriados.De(e, f)?.Descripcion, sinDatos, e.SeccionId is int sec && sinTope.Contains(sec) ? reglasSinTope : reglas, jornada, horarios.Horario(e.Id, f), jus?.Id, RelojHabitual: habitual.TryGetValue(e.Id, out var h) ? h : null,
                    HorasJustificacion: jus?.Horas, Reduccion: reduccion));
            }
        return await CompletarEntradasEsperadasAsync(filas, cfg);
    }

    /// <summary>
    /// Hoy, a quien todavia no fichó se le busca a que hora tendria que entrar, para separar a los que ya
    /// deberian estar ("Todavía no fichó") de los que entran mas tarde (turno tarde o noche).
    /// </summary>
    private async Task<List<FilaDia>> CompletarEntradasEsperadasAsync(List<FilaDia> filas, ValoresConfiguracion cfg)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var ahora = DateTime.Now;
        var pendientes = filas.Where(f => f.Fecha == hoy && f.Dia == null && f.Laborable && f.Justificacion == null && f.Feriado == null && !f.RelojSinDatos).ToList();
        if (pendientes.Count == 0) return filas;

        var esperadas = new Dictionary<int, EntradaEsperada>();
        var inicioHoy = hoy.ToDateTime(TimeOnly.MinValue);
        foreach (var f in pendientes)
            if ((f.Jornada?.Entrada1 ?? f.Jornada?.EntradaTope) is int minutos)
                esperadas[f.Empleado.Id] = new EntradaEsperada(inicioHoy.AddMinutes(minutos), true);

        // Sin hora en el horario: la primera entrada del ultimo dia trabajado de las dos semanas anteriores.
        var sinHora = pendientes.Select(f => f.Empleado.Id).Where(id => !esperadas.ContainsKey(id)).ToList();
        if (sinHora.Count > 0)
            foreach (var g in (await consulta.ArmarAsync(sinHora, hoy.AddDays(-14), hoy.AddDays(-1), cfg.ReglasArmado)).GroupBy(d => d.EmpleadoId))
            {
                var entrada = g.OrderByDescending(d => d.Dia.Fecha).Select(d => d.Dia.Tramos.FirstOrDefault(t => t.Entrada != null)?.Entrada).FirstOrDefault(e => e != null);
                if (entrada != null) esperadas[g.Key] = new EntradaEsperada(inicioHoy.Add(entrada.FechaHora.TimeOfDay), false);
            }

        var cambiar = new HashSet<FilaDia>(pendientes, ReferenceEqualityComparer.Instance);
        return filas.Select(f => cambiar.Contains(f) ? f with { Esperada = esperadas.GetValueOrDefault(f.Empleado.Id), Ahora = ahora } : f).ToList();
    }

    /// <summary>
    /// "VACACIONES" -> "Vacaciones" (los motivos de Cronos vienen en mayusculas). Las siglas quedan como siglas: "A.R.T." -> "ART",
    /// y las de Configuracion (CM, HS...) en mayusculas.
    /// </summary>
    public static string Capitalizar(string texto)
    {
        if (string.IsNullOrEmpty(texto) || texto != texto.ToUpperInvariant()) return texto;
        var ar = new System.Globalization.CultureInfo("es-AR");
        var palabras = texto.Split(' ');
        for (int i = 0; i < palabras.Length; i++)
        {
            var p = palabras[i];
            if (System.Text.RegularExpressions.Regex.IsMatch(p, @"^(\p{L}\.){2,}$")) palabras[i] = p.Replace(".", "");
            else if (!Asistencia.Datos.Textos.Siglas.Contains(p.TrimEnd('.', ',', '-', ')').TrimStart('('))) palabras[i] = p.ToLower(ar);
        }
        var r = string.Join(' ', palabras);
        return r.Length == 0 ? r : char.ToUpper(r[0], ar) + r[1..];
    }
}
