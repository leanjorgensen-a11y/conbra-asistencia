using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Reduccion de jornada (lactancia): el dia pide menos horas normales, en proporcion a la jornada (con 60 minutos por cada 8
/// horas: 8 h → 7, 4 h → 3:30). Lo trabajado de mas queda como extra. En un flexible baja la cantidad de normales; en un
/// horario fijo, la persona sale antes (7 a 15 → 7 a 14) y lo que haga despues es extra.
/// </summary>
public static class ReduccionJornada
{
    public const int JornadaCompleta = 8 * 60;

    /// <summary>Minutos que se reducen de una jornada que pide <paramref name="teorico"/> minutos.</summary>
    public static int Minutos(int teorico, int minutosPorJornada) =>
        teorico <= 0 || minutosPorJornada <= 0 ? 0 : (int)Math.Round(teorico * minutosPorJornada / (double)JornadaCompleta, MidpointRounding.AwayFromZero);

    /// <summary>La jornada del dia con la reduccion (una copia: la original es la del horario, compartida).</summary>
    public static Jornada? Aplicar(Jornada? jornada, Horario? horario, int minutosPorJornada, int descansoIncluido, int conceptoNormales,
        int jornadaMinimaConDescanso = CalculadorHoras.JornadaMinimaConDescanso)
    {
        if (jornada == null || minutosPorJornada <= 0) return jornada;
        bool flexible = horario?.Tipo == TipoHorario.Flexible || jornada.Concepto1Id != null;
        // Un fijo de 7 a 15 es "de 8 horas" aunque pida 7:30 por el descanso incluido: la base es el horario entero.
        int baseJornada = flexible ? SaldoHoras.Teorico(horario, jornada, descansoIncluido, conceptoNormales, jornadaMinimaConDescanso)
            : jornada is { Entrada1: int e1, Salida1: int s1 } ? s1 - e1 + (jornada.Entrada2 is int e2 && jornada.Salida2 is int s2 ? s2 - e2 : 0) : 0;
        int menos = Minutos(baseJornada, minutosPorJornada);
        if (menos == 0) return jornada;
        var j = jornada.Copia();
        if (flexible)
        {
            if (j.Concepto1Id == conceptoNormales && j.Cantidad1 is int c) j.Cantidad1 = Math.Max(0, c - menos);
        }
        else if (j.Entrada2 != null && j.Salida2 is int fin2) j.Salida2 = fin2 - menos;
        else if (j.Salida1 is int fin1) j.Salida1 = fin1 - menos;
        return j;
    }
}
