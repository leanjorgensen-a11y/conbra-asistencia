using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>Reglas del saldo de horas: que conceptos compensan deuda y desde cuantos minutos un faltante es deuda.</summary>
/// <param name="UnidadDeudaMinutos">
/// Lo que le falta en un dia trabajado (llegar tarde, irse antes) se redondea hacia arriba a esta unidad, como Cronos
/// en la columna hDsto: 17 minutos de salida anticipada descuentan media hora. 1 = minuto a minuto.
/// </param>
public sealed record ReglasSaldo(int? ConceptoExtras50, int? ConceptoExtras100, int ToleranciaMinutos = 5, int UnidadDeudaMinutos = 1);

/// <summary>Un dia en el saldo de horas: lo teorico, lo trabajado y como queda la deuda.</summary>
public sealed class DiaSaldo
{
    public required DateOnly Fecha { get; init; }
    /// <summary>Horas que tenia que trabajar (0 si no le toca, feriado, novedad o dia optativo).</summary>
    public required int Teorico { get; init; }
    public required int Trabajado { get; init; }
    /// <summary>
    /// Horas normales que le reconoce el horario (en un corrido, desde la hora de entrada: llegar antes no suma). Si esta,
    /// lo que le falta en el dia se mide con esto, como Cronos; si no, con <see cref="Trabajado"/>.
    /// </summary>
    public int? Normales { get; init; }
    /// <summary>Lo que cuenta para medir lo que le falto: las normales reconocidas o, si no hay, lo trabajado.</summary>
    public int Cumplido => Normales ?? Trabajado;
    /// <summary>Horas calculadas del dia: la compensacion les descuenta las extras que cubren deuda.</summary>
    public HorasDia? Horas { get; init; }
    /// <summary>Falta sin justificar (le tocaba trabajar, no fichó y no tiene novedad): su teorico entero es deuda.</summary>
    public bool Falta { get; init; }
    /// <summary>
    /// Dia compensable ya pasado (el sabado de las 44 horas): lo que le falte para su teorico, aunque no venga, se cubre
    /// con las extras de esa semana (ver <see cref="SaldoHoras.CompensarSemana"/>); no es falta. El sabado que todavia no
    /// llego no se marca: la persona todavia puede venir.
    /// </summary>
    public bool Compensable { get; init; }
    /// <summary>En un dia compensable: lo que le faltaba y se cubrio con extras de la semana.</summary>
    public int CubiertoSemana { get; set; }
    /// <summary>Extras de este dia (en horas normales) que cubrieron el dia compensable de la semana: no se pagan.</summary>
    public int ParaCompensable { get; set; }
    /// <summary>Lo que le falto en un dia compensable, antes de cubrirlo con las extras de la semana.</summary>
    public int FaltanteCompensable(int tolerancia) =>
        Compensable && Teorico > 0 && Horas?.Incompleto != true && Teorico - Cumplido >= Math.Max(1, tolerancia) ? Teorico - Cumplido : 0;

    /// <summary>Deuda con la que llega al dia.</summary>
    public int DeudaAntes { get; set; }
    /// <summary>Lo que le falto este dia para su teorico (genera deuda).</summary>
    public int Debe { get; set; }
    /// <summary>Deuda cubierta este dia con sus extras (en horas normales: una hora al 100 cubre dos).</summary>
    public int Compensado { get; set; }
    /// <summary>Extras que no se pagan porque cubrieron deuda, por concepto.</summary>
    public Dictionary<int, int> ExtrasUsadas { get; } = [];
    public int DeudaDespues { get; set; }
}

/// <summary>
/// Saldo de horas continuo (banco de horas): lo que falta en un dia trabajado (llegada tarde, salida antes, dia corto)
/// queda como deuda y se descuenta de las extras de los dias siguientes antes de pagarlas: primero las del 50, hora por
/// hora; despues las del 100, que cubren el doble. La deuda pasa de un mes al otro hasta cubrirse. Una falta sin
/// justificar suma su jornada a la deuda (si despues se carga el certificado, deja de contar). Un dia incompleto (falta
/// una fichada) no cuenta hasta corregirlo.
/// </summary>
public static class SaldoHoras
{
    /// <summary>
    /// Horas teoricas de una jornada: en un flexible, la cantidad de normales; en un horario fijo, la jornada menos el
    /// descanso incluido (7 a 15 con 30 min de descanso = 7:30; un sabado de 8 a 12, sin descanso, son 4 horas).
    /// </summary>
    public static int Teorico(Horario? horario, Jornada? jornada, int descansoIncluido, int conceptoNormales,
        int jornadaMinimaConDescanso = CalculadorHoras.JornadaMinimaConDescanso)
    {
        if (jornada == null) return 0;
        if (horario?.Tipo == TipoHorario.Flexible || jornada.Concepto1Id != null)
            return jornada.Concepto1Id == conceptoNormales ? jornada.Cantidad1 ?? 0 : 0;
        if (jornada is not { Entrada1: int e1, Salida1: int s1 }) return 0;
        int minutos = s1 - e1 + (jornada.Entrada2 is int e2 && jornada.Salida2 is int s2 ? s2 - e2 : 0);
        int descanso = jornada.Entrada2 == null && horario?.PausaDescuento != DescuentoPausa.Real
            ? CalculadorHoras.DescansoIncluido(jornada, minutos, descansoIncluido, jornadaMinimaConDescanso) : 0;
        return Math.Max(0, minutos - descanso);
    }

    /// <summary>
    /// Dias compensables (el sabado de las 44 horas semanales): lo que le falto ese dia se cubre con las extras de la
    /// misma semana, de lunes a domingo, empezando por los dias anteriores (primero las del 50, despues las del 100, que
    /// cubren el doble). Es lo que Cronos descuenta en la columna hDsto. Lo que no alcance queda como deuda (en
    /// <see cref="Compensar"/>). Se llama antes de <see cref="Compensar"/>.
    /// </summary>
    public static void CompensarSemana(IEnumerable<DiaSaldo> dias, ReglasSaldo reglas)
    {
        var lista = dias.OrderBy(x => x.Fecha).ToList();
        foreach (var d in lista)
        {
            int falta = d.FaltanteCompensable(reglas.ToleranciaMinutos);
            if (falta == 0) continue;
            var lunes = d.Fecha.AddDays(-(((int)d.Fecha.DayOfWeek + 6) % 7));
            var semana = lista.Where(x => x.Fecha >= lunes && x.Fecha < lunes.AddDays(7) && x.Horas is { Incompleto: false })
                .OrderBy(x => x.Fecha > d.Fecha).ThenBy(x => x.Fecha).ToList();
            foreach (var concepto in new[] { reglas.ConceptoExtras50, reglas.ConceptoExtras100 })
            {
                if (concepto is not int c) continue;
                int vale = c == reglas.ConceptoExtras100 ? 2 : 1; // una hora al 100 cubre dos
                foreach (var x in semana)
                {
                    int pendiente = falta - d.CubiertoSemana;
                    if (pendiente <= 0) break;
                    int usa = Math.Min(x.Horas!.Minutos(c), (pendiente + vale - 1) / vale);
                    if (usa <= 0) continue;
                    Restar(x.Horas, x, c, usa);
                    int cubre = Math.Min(pendiente, usa * vale);
                    d.CubiertoSemana += cubre; x.ParaCompensable += cubre;
                }
            }
        }
    }

    /// <summary>
    /// Una jornada que termina al dia siguiente desde esta hora es de turno noche (la de tarde termina a las 00:00).
    /// Se cambia en Configuracion.
    /// </summary>
    public const int FinTurnoNoche = 3 * 60;

    /// <summary>
    /// Semana de turno noche: la mayoria de las jornadas de lunes a viernes terminan al dia siguiente, de madrugada (22 a 6,
    /// o los turnos de 12 horas de 18 a 6). El que trabajo de noche no debe el sabado compensable (en Cronos, RRHH tacha
    /// ese descuento a mano).
    /// </summary>
    public static bool SemanaDeNoche(IEnumerable<(DateTime Entrada, DateTime Salida)> jornadasLunesAViernes, int finTurnoNoche = FinTurnoNoche)
    {
        var j = jornadasLunesAViernes.ToList();
        return j.Count > 0 && j.Count(x => x.Salida.Date > x.Entrada.Date && x.Salida.Hour * 60 + x.Salida.Minute >= finTurnoNoche) * 2 > j.Count;
    }

    /// <summary>Recorre los dias en orden: primero las extras del dia cubren la deuda que trae, despues suma lo que le falto.</summary>
    public static int Compensar(IEnumerable<DiaSaldo> dias, ReglasSaldo reglas, int deudaInicial = 0)
    {
        int deuda = deudaInicial;
        foreach (var d in dias.OrderBy(x => x.Fecha))
        {
            d.DeudaAntes = deuda;
            if (d.Compensable && d.Horas == null)
            {
                // No vino: lo que las extras de la semana no cubrieron queda como deuda.
                d.Debe = Math.Max(0, d.FaltanteCompensable(reglas.ToleranciaMinutos) - d.CubiertoSemana);
                deuda += d.Debe;
            }
            else if (d.Falta && d.Horas == null && d.Teorico > 0) { d.Debe = d.Teorico; deuda += d.Debe; }
            else if (d.Horas is { Incompleto: false } h)
            {
                if (deuda > 0 && reglas.ConceptoExtras50 is int c50 && h.Minutos(c50) > 0)
                {
                    int usa = Math.Min(h.Minutos(c50), deuda);
                    Restar(h, d, c50, usa);
                    deuda -= usa; d.Compensado += usa;
                }
                if (deuda > 0 && reglas.ConceptoExtras100 is int c100 && h.Minutos(c100) > 0)
                {
                    int usa = Math.Min(h.Minutos(c100), (deuda + 1) / 2); // una hora al 100 cubre dos
                    int cubre = Math.Min(deuda, usa * 2);
                    Restar(h, d, c100, usa);
                    deuda -= cubre; d.Compensado += cubre;
                }
                if (d.Compensable)
                {
                    d.Debe = Math.Max(0, d.FaltanteCompensable(reglas.ToleranciaMinutos) - d.CubiertoSemana);
                    deuda += d.Debe;
                }
                else if (d.Teorico > 0 && d.Trabajado > 0 && d.Teorico - d.Cumplido >= Math.Max(1, reglas.ToleranciaMinutos))
                {
                    int u = Math.Max(1, reglas.UnidadDeudaMinutos);
                    d.Debe = (d.Teorico - d.Cumplido + u - 1) / u * u;
                    deuda += d.Debe;
                }
            }
            d.DeudaDespues = deuda;
        }
        return deuda;
    }

    private static void Restar(HorasDia h, DiaSaldo d, int concepto, int minutos)
    {
        if (minutos <= 0) return;
        h.Conceptos[concepto] -= minutos;
        if (h.Conceptos[concepto] <= 0) h.Conceptos.Remove(concepto);
        d.ExtrasUsadas[concepto] = d.ExtrasUsadas.GetValueOrDefault(concepto) + minutos;
    }
}
