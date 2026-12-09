using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>Reglas generales del calculo de horas (en Cronos: cfgasistencia).</summary>
public sealed record ReglasHoras(
    int ConceptoNormales,
    int? ConceptoFeriado,
    int ExtrasMinimoMinutos = 30,
    int ExtrasMaximoMinutos = 0,
    int? SabadoInglesConcepto = null,
    int SabadoInglesDesde = 13 * 60,
    int DescansoIncluidoMinutos = 30,
    int? ConceptoDiaSinHorario = null,
    int? NocturnasDesde = 21 * 60,
    int NocturnasHasta = 5 * 60,
    int NocturnasUnidad = 60,
    int NocturnasTolerancia = 0,
    bool DomingoAl100 = false,
    bool SabadoInglesTodoAl100 = false,
    int JornadaMinimaConDescanso = CalculadorHoras.JornadaMinimaConDescanso,
    IReadOnlySet<int>? MotivosSalidaTrabajada = null);

/// <summary>Redondeo de un concepto: unidad (UL) y tolerancia (TOL), en minutos.</summary>
public sealed record Redondeo(int Unidad, int Tolerancia);

/// <summary>Horas de un dia por concepto (ya redondeadas) y lo que no se pudo pagar, con el motivo.</summary>
public sealed class HorasDia
{
    public Dictionary<int, int> Conceptos { get; } = [];
    /// <summary>Se trabajo sin horario que lo cubra (dia sin jornada): RRHH decide como se paga.</summary>
    public int MinutosSinHorario { get; set; }
    /// <summary>Trabajado fuera de la franja de extras o por encima de los topes del horario: no se paga.</summary>
    public int MinutosNoComputados { get; set; }
    /// <summary>Horas nocturnas (plus aparte, ya redondeadas): lo trabajado en la franja nocturna del horario.</summary>
    public int MinutosNocturnos { get; set; }
    /// <summary>Falta una fichada: no se puede calcular hasta completarla.</summary>
    public bool Incompleto { get; set; }
    public List<string> Notas { get; } = [];
    public int Minutos(int concepto) => Conceptos.GetValueOrDefault(concepto);
}

/// <summary>
/// Calcula las horas a liquidar de un dia, con las reglas de Cronos (manual de Asis XXI):
/// - Flexible: las primeras Cantidad1 horas van a Concepto1, las siguientes Cantidad2 a Concepto2, etc.
/// - Corrido / partido: dentro del horario, normales; antes de entrar, extras anteriores; en el corte,
///   intermedias; despues de salir, posteriores. Solo dentro de la franja de extras (VentanaDesde/Hasta).
/// - Feriado que paga como feriado: todo lo trabajado va al concepto de feriado.
/// - Sabado ingles: las extras del sabado desde las 13:00 y las del domingo van a su concepto (extras 100).
/// - Domingo al 100 (opcional): tambien las normales trabajadas en domingo pasan a ese concepto.
/// - Sabado ingles todo al 100 (opcional): tambien las normales del sabado desde las 13:00 (como Cronos).
/// - Redondeo por concepto (UL y TOL); con mas de un tramo, parcial (cada tramo) o total (Horario.Calculo).
/// - Extras por debajo del minimo diario no se pagan.
/// - Nocturnas: lo trabajado en la franja nocturna (21 a 05) se informa aparte como plus, sin descontarlo
///   de las normales ni de las extras. El horario puede usar la franja general, una propia o ninguna.
/// </summary>
public static class CalculadorHoras
{
    /// <summary>
    /// El descanso incluido de Configuracion (30 min en 7 a 15) solo va en jornadas de mas de 6 horas: un sabado de 8 a 12
    /// son 4 horas de trabajo. Una pausa cargada en el horario (Jornada.PausaMinutos) se respeta siempre. Se cambia en Configuracion.
    /// </summary>
    public const int JornadaMinimaConDescanso = 6 * 60;

    public static int DescansoIncluido(Jornada jornada, int jornadaMin, int descansoGeneral, int jornadaMinima = JornadaMinimaConDescanso) =>
        Math.Min(jornada.PausaMinutos ?? (jornadaMin > jornadaMinima ? descansoGeneral : 0), jornadaMin);

    public static HorasDia Calcular(DiaFichado dia, Horario? horario, Jornada? jornada, ReglasHoras reglas,
        IReadOnlyDictionary<int, Redondeo> redondeos, bool calculaExtras = true, bool sabadoIngles = true, bool feriadoPagaFeriado = false,
        Func<DateOnly, bool>? esFeriado = null)
    {
        var r = new HorasDia();
        if (dia.Incompleto) { r.Incompleto = true; return r; }
        if (horario?.PausaDescuento == DescuentoPausa.SinControl) dia = dia.SinSalidas();
        // Salida al laboratorio o al medico justificada: cuenta como trabajada (no se descuenta y puede dar extras).
        else if (reglas.MotivosSalidaTrabajada is { Count: > 0 } trabajadas) dia = dia.ConSalidasTrabajadas(trabajadas);
        // Personal de fin de semana: el sabado y el domingo son su jornada comun, sin sabado ingles ni domingo al 100.
        bool finDeSemana = horario?.ModoSabado == ModoSabado.FinDeSemana;
        if (finDeSemana) { sabadoIngles = false; reglas = reglas with { DomingoAl100 = false }; }
        var fecha = dia.Fecha.ToDateTime(TimeOnly.MinValue);

        var tramos = dia.Tramos.Select(t => (Desde: t.Entrada!.FechaHora, Hasta: t.Salida!.FechaHora)).ToList();
        r.MinutosNocturnos = Nocturnos(tramos, horario, reglas);

        // Cada minuto trabajado recibe un concepto (o ninguno). Los tramos seguidos del mismo concepto
        // forman un periodo, que es la unidad del redondeo parcial.
        var minutos = new List<(DateTime Momento, int? Concepto)>();
        int feriadoCruce = 0;
        int acumulado = 0;
        foreach (var t in tramos)
            for (var m = Minuto(t.Desde); m < Minuto(t.Hasta); m = m.AddMinutes(1))
            {
                int desdeInicio = (int)(m - fecha).TotalMinutes; // minutos desde la medianoche del dia de la jornada
                int? c;
                // En un turno que cruza la medianoche, las horas que caen en un dia feriado (el turno noche que entra la
                // vispera y sale el feriado a las 6) se pagan ademas como feriado, como hace RRHH: el turno sigue contando
                // sus horas normales y esas horas se suman aparte (ver despues de los redondeos).
                // Al personal de fin de semana no: su turno del domingo es jornada comun aunque termine en el feriado.
                bool cruzaDia = m.Date > fecha;
                if (!feriadoPagaFeriado && !finDeSemana && cruzaDia && esFeriado?.Invoke(DateOnly.FromDateTime(m)) == true) feriadoCruce++;
                // Personal de fin de semana en un feriado: lo que cae el dia siguiente (que no es de su jornada) va como dia sin horario.
                if (feriadoPagaFeriado && finDeSemana && cruzaDia && reglas.ConceptoDiaSinHorario is int sinHorario
                    && esFeriado?.Invoke(DateOnly.FromDateTime(m)) != true) c = sinHorario;
                else if (feriadoPagaFeriado && reglas.ConceptoFeriado != null) c = reglas.ConceptoFeriado;
                else if (jornada == null)
                {
                    // Dia sin horario (por ejemplo, un sabado para quien trabaja de lunes a viernes): segun Configuracion,
                    // se paga como el concepto elegido (con sabado ingles) o queda para que RRHH decida.
                    if (reglas.ConceptoDiaSinHorario == null) { r.MinutosSinHorario++; continue; }
                    c = reglas.ConceptoDiaSinHorario;
                }
                else if (horario?.Tipo == TipoHorario.Flexible || jornada.Concepto1Id != null) c = Escalon(jornada, acumulado++);
                else c = PorFranja(jornada, desdeInicio, reglas.ConceptoNormales);
                if (c == null) { r.MinutosNoComputados++; continue; }
                if (c != reglas.ConceptoNormales && c != reglas.ConceptoFeriado && sabadoIngles && reglas.SabadoInglesConcepto is int si
                    && (m.DayOfWeek == DayOfWeek.Sunday || (m.DayOfWeek == DayOfWeek.Saturday && m.TimeOfDay.TotalMinutes >= reglas.SabadoInglesDesde)))
                    c = si;
                minutos.Add((m, c));
            }

        // Sabado de sucursales: la manana hasta las 13 da las normales; la tarde, al 100, y completa lo que falte a mitad de valor.
        if (!feriadoPagaFeriado && sabadoIngles && horario?.ModoSabado == ModoSabado.CompensaConLaTarde && dia.Fecha.DayOfWeek == DayOfWeek.Saturday
            && reglas.SabadoInglesConcepto is int cien && jornada is { Cantidad1: int jornadaSabado } && jornada.Concepto1Id == reglas.ConceptoNormales)
            CompensarSabado(minutos, jornada, jornadaSabado, cien, reglas);

        // Horario fijo: tiene que trabajar la jornada menos el descanso incluido (7 a 15 con 30 min = 7:30).
        // Si dentro del horario trabajo menos (llego tarde o se tomo mas almuerzo), lo que se queda antes o
        // despues primero compensa ese faltante; solo lo que sobra es extra. Las normales son lo trabajado
        // mas el descanso incluido, con la jornada como tope.
        if (!feriadoPagaFeriado && jornada is { Entrada1: int e1, Salida1: int s1 } && horario?.Tipo != TipoHorario.Flexible && jornada.Concepto1Id == null)
        {
            int jornadaMin = s1 - e1 + (jornada.Entrada2 is int e2 && jornada.Salida2 is int s2 ? s2 - e2 : 0);
            int descanso = jornada.Entrada2 == null && horario?.PausaDescuento != DescuentoPausa.Real
                ? DescansoIncluido(jornada, jornadaMin, reglas.DescansoIncluidoMinutos, reglas.JornadaMinimaConDescanso) : 0;
            int dentro = minutos.Count(x => x.Concepto == reglas.ConceptoNormales);
            int falta = Math.Max(0, jornadaMin - descanso - dentro);
            for (int i = minutos.Count - 1; i >= 0 && falta > 0; i--) // se compensa con lo ultimo trabajado
                if (minutos[i].Concepto != reglas.ConceptoNormales)
                {
                    minutos[i] = (minutos[i].Momento, reglas.ConceptoNormales);
                    falta--;
                }
            int normales = minutos.Count(x => x.Concepto == reglas.ConceptoNormales);
            int sumar = Math.Max(0, Math.Min(jornadaMin, normales + descanso) - normales);
            for (int k = 0; k < sumar; k++) minutos.Add((DateTime.MinValue, reglas.ConceptoNormales));
            if (sumar > 0) minutos.Sort((a, b) => a.Momento.CompareTo(b.Momento));
        }

        // Domingo al 100 y sabado ingles todo al 100: las normales del domingo y las del sabado desde las 13 pasan al
        // concepto del 100 minuto a minuto (asi se redondea el total). Son horas de la jornada: se cuentan aparte para
        // que no las afecten el minimo de extras, el tope ni que a la persona no se le calculen extras.
        int protegidos = 0;
        bool sabadoTodoAl100 = horario?.ModoSabado switch // el horario puede cambiar la regla general
        {
            ModoSabado.TodoAl100 => true,
            ModoSabado.SoloExtras or ModoSabado.CompensaConLaTarde => false,
            _ => reglas.SabadoInglesTodoAl100,
        };
        if (!feriadoPagaFeriado && reglas.SabadoInglesConcepto is int al100 && (reglas.DomingoAl100 || (sabadoTodoAl100 && sabadoIngles)))
            for (int i = 0; i < minutos.Count; i++)
            {
                if (minutos[i].Concepto != reglas.ConceptoNormales) continue;
                var m = minutos[i].Momento;
                bool domingo = reglas.DomingoAl100 && (m == DateTime.MinValue ? dia.Fecha.DayOfWeek : m.DayOfWeek) == DayOfWeek.Sunday;
                bool sabado = sabadoTodoAl100 && sabadoIngles && m != DateTime.MinValue
                    && m.DayOfWeek == DayOfWeek.Saturday && m.TimeOfDay.TotalMinutes >= reglas.SabadoInglesDesde;
                if (!domingo && !sabado) continue;
                minutos[i] = (m, al100);
                protegidos++;
            }

        // Periodos: minutos seguidos del mismo concepto. Un hueco (el almuerzo) no corta el periodo:
        // lo corta el cambio de concepto (por ejemplo, extras antes de entrar y despues de salir).
        var periodos = new List<(int Concepto, int Minutos)>();
        for (int i = 0; i < minutos.Count; i++)
        {
            bool sigue = i > 0 && minutos[i].Concepto == minutos[i - 1].Concepto;
            if (sigue) periodos[^1] = (periodos[^1].Concepto, periodos[^1].Minutos + 1);
            else periodos.Add((minutos[i].Concepto!.Value, 1));
        }

        bool parcial = horario?.Calculo != "T";
        foreach (var g in periodos.GroupBy(p => p.Concepto))
        {
            var red = redondeos.GetValueOrDefault(g.Key, new Redondeo(1, 0));
            int total = parcial && g.Key != reglas.ConceptoNormales
                ? g.Sum(p => Redondear(p.Minutos, red))
                : Redondear(g.Sum(p => p.Minutos), red);
            if (total > 0) r.Conceptos[g.Key] = total;
        }

        if (feriadoCruce > 0 && reglas.ConceptoFeriado is int cf)
        {
            int fer = Redondear(feriadoCruce, redondeos.GetValueOrDefault(cf, new Redondeo(1, 0)));
            if (fer > 0) r.Conceptos[cf] = r.Conceptos.GetValueOrDefault(cf) + fer;
        }

        // Extras: sin calculo de extras para la persona, por debajo del minimo diario o por encima del maximo.
        // La parte del 100 que viene de normales (domingo, sabado desde las 13) no es extra: se separa para los filtros.
        int protegido = protegidos > 0 && reglas.SabadoInglesConcepto is int c100
            ? Math.Min(r.Conceptos.GetValueOrDefault(c100), Redondear(protegidos, redondeos.GetValueOrDefault(c100, new Redondeo(1, 0))))
            : 0;
        int Extra(int k) => r.Conceptos[k] - (k == reglas.SabadoInglesConcepto ? protegido : 0);
        void Quitar(int k, int minutosQuitar)
        {
            r.Conceptos[k] -= minutosQuitar;
            if (r.Conceptos[k] <= 0) r.Conceptos.Remove(k);
        }
        var extras = r.Conceptos.Keys.Where(k => k != reglas.ConceptoNormales && k != reglas.ConceptoFeriado && Extra(k) > 0).ToList();
        int totalExtras = extras.Sum(Extra);
        if (extras.Count > 0 && !calculaExtras)
        {
            foreach (var k in extras) Quitar(k, Extra(k));
            r.Notas.Add("No se le calculan horas extras.");
        }
        else if (extras.Count > 0 && totalExtras < reglas.ExtrasMinimoMinutos)
        {
            foreach (var k in extras) Quitar(k, Extra(k));
            r.Notas.Add($"Extras por debajo del mínimo diario ({reglas.ExtrasMinimoMinutos} min).");
        }
        else if (reglas.ExtrasMaximoMinutos > 0 && totalExtras > reglas.ExtrasMaximoMinutos)
        {
            int sobra = totalExtras - reglas.ExtrasMaximoMinutos;
            foreach (var k in extras.OrderByDescending(k => k)) // se recorta primero el concepto mas alto
            {
                int quita = Math.Min(sobra, Extra(k));
                Quitar(k, quita); sobra -= quita;
            }
            r.Notas.Add($"Extras recortadas al máximo diario ({reglas.ExtrasMaximoMinutos / 60} h).");
        }
        return r;
    }

    /// <summary>
    /// Redondea a multiplos de la unidad: si a lo calculado le faltan como mucho TOL minutos para completar
    /// la unidad siguiente, se redondea hacia arriba; si no, hacia abajo. Ej. UL 30 y TOL 5: 1:25 da 1:30, 1:24 da 1:00.
    /// </summary>
    public static int Redondear(int minutos, Redondeo r)
    {
        if (r.Unidad <= 1 || minutos <= 0) return Math.Max(0, minutos);
        int abajo = minutos / r.Unidad * r.Unidad;
        int resto = minutos - abajo;
        return resto > 0 && r.Unidad - resto <= r.Tolerancia ? abajo + r.Unidad : abajo;
    }

    /// <summary>Minutos trabajados dentro de la franja nocturna (puede cruzar la medianoche), redondeados.</summary>
    private static int Nocturnos(List<(DateTime Desde, DateTime Hasta)> tramos, Horario? horario, ReglasHoras reglas)
    {
        int? desde = reglas.NocturnasDesde;
        int hasta = reglas.NocturnasHasta;
        if (horario?.Nocturnas == ModoNocturnas.No) return 0;
        if (horario is { Nocturnas: ModoNocturnas.Propias, NocturnasDesde: int hd, NocturnasHasta: int hh }) { desde = hd; hasta = hh; }
        if (desde is not int d || d == hasta) return 0;
        int n = 0;
        foreach (var t in tramos)
            for (var m = Minuto(t.Desde); m < Minuto(t.Hasta); m = m.AddMinutes(1))
            {
                int h = m.Hour * 60 + m.Minute;
                if (d < hasta ? h >= d && h < hasta : h >= d || h < hasta) n++;
            }
        return Redondear(n, new Redondeo(reglas.NocturnasUnidad, reglas.NocturnasTolerancia));
    }

    private static DateTime Minuto(DateTime d) => new(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0);

    /// <summary>
    /// Sabado de sucursales (<see cref="ModoSabado.CompensaConLaTarde"/>). Antes de las 13: la jornada (4 h) normal y el resto segun los
    /// escalones (al 50). Desde las 13: todo al 100. Si a la manana no se completo la jornada, lo que falta se toma de la tarde a mitad
    /// de valor: cada minuto de la tarde vale dos normales. Los minutos "agregados" (sin hora) completan las normales.
    /// </summary>
    private static void CompensarSabado(List<(DateTime Momento, int? Concepto)> minutos, Jornada jornada, int jornadaMin, int cien, ReglasHoras reglas)
    {
        int manana = 0, tarde = 0;
        for (int i = 0; i < minutos.Count; i++)
        {
            var m = minutos[i].Momento;
            bool esManana = m.DayOfWeek == DayOfWeek.Saturday && m.TimeOfDay.TotalMinutes < reglas.SabadoInglesDesde;
            minutos[i] = (m, esManana ? Escalon(jornada, manana++) : cien);
            if (!esManana) tarde++;
        }
        int falta = Math.Max(0, jornadaMin - manana);
        int tomados = Math.Min(tarde, (falta + 1) / 2);
        for (int i = 0, k = 0; i < minutos.Count && k < tomados; i++)
            if (minutos[i].Concepto == cien) { minutos[i] = (minutos[i].Momento, reglas.ConceptoNormales); k++; }
        for (int k = Math.Min(falta, 2 * tomados) - tomados; k > 0; k--) minutos.Add((DateTime.MinValue, reglas.ConceptoNormales));
        minutos.Sort((a, b) => a.Momento.CompareTo(b.Momento));
    }

    /// <summary>Flexible: el minuto numero <paramref name="n"/> trabajado del dia, segun los topes de cada concepto.</summary>
    private static int? Escalon(Jornada j, int n)
    {
        foreach (var (c, q) in new[] { (j.Concepto1Id, j.Cantidad1), (j.Concepto2Id, j.Cantidad2), (j.Concepto3Id, j.Cantidad3) })
        {
            if (c == null || q is not > 0) continue;
            if (n < q) return c;
            n -= q.Value;
        }
        return null; // por encima de todos los topes
    }

    /// <summary>Corrido o partido: el concepto segun en que parte del dia cae el minuto.</summary>
    private static int? PorFranja(Jornada j, int m, int normales)
    {
        if (j.VentanaDesde is int vd && m < vd) return null;
        if (j.VentanaHasta is int vh && m >= vh) return null;
        if (j.Entrada1 is not int e1 || j.Salida1 is not int s1)
            return j.ConceptoDespuesId ?? j.ConceptoAntesId; // franco que paga extras si se trabaja
        if (m < e1) return j.ConceptoAntesId;
        if (m < s1) return normales;
        if (j.Entrada2 is int e2 && j.Salida2 is int s2)
        {
            if (m < e2) return j.ConceptoDentroId;
            if (m < s2) return normales;
        }
        return j.ConceptoDespuesId;
    }
}
