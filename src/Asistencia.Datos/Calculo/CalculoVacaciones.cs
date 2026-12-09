namespace Asistencia.Datos.Calculo;

/// <summary>Dias que corresponden en un año y como se calcularon (Tramo por antiguedad o Prorrateo del primer año).</summary>
public sealed record DerechoVacaciones(int Dias, int AntiguedadAnios, string Tipo);

/// <summary>
/// Reglas de vacaciones (las mismas del modulo "Central" de Bragatex RRHH, central_lib.php):
/// - Dias por antiguedad al 31/12, en dias habiles: hasta 5 años 10; hasta 10, 15; hasta 20, 20; mas de 20, 25.
///   La antiguedad se cuenta desde la fecha reconocida (si la hay) o desde el ingreso.
/// - Primer año: si entro desde el 1/7, 1 dia cada 20 dias corridos trabajados hasta el 31/12.
/// - Egreso: 1 dia cada 20 dias corridos trabajados en el año de la baja.
/// - Las tomas se cuentan en dias habiles (lunes a viernes sin feriados) y se descuentan del año mas viejo primero.
/// </summary>
public static class CalculoVacaciones
{
    public const string Tramo = "Tramo";
    public const string Prorrateo = "Prorrateo";

    /// <summary>Años completos entre la fecha base y la de corte.</summary>
    public static int AntiguedadAnios(DateOnly baseFecha, DateOnly corte)
    {
        if (corte < baseFecha) return 0;
        int años = corte.Year - baseFecha.Year;
        if (corte.Month < baseFecha.Month || (corte.Month == baseFecha.Month && corte.Day < baseFecha.Day)) años--;
        return años;
    }

    /// <summary>
    /// Dias por tramo. Exacto = la antiguedad es justo esa cantidad de años sin dias de mas (el aniversario cae el
    /// mismo 31/12): todavia no "supera" el tramo.
    /// </summary>
    public static int DiasPorTramo(int antiguedadAnios, bool exacto = false)
    {
        bool Supera(int n) => antiguedadAnios > n || (antiguedadAnios == n && !exacto);
        if (!Supera(5)) return 10;
        if (!Supera(10)) return 15;
        if (!Supera(20)) return 20;
        return 25;
    }

    /// <summary>Prorrateo del primer año (solo si el año es el de ingreso y entro desde el 1/7). Null si no aplica.</summary>
    public static int? ProrrateoIngreso(DateOnly ingreso, int anio)
    {
        if (ingreso.Year != anio || ingreso < new DateOnly(anio, 7, 1)) return null;
        int dias = new DateOnly(anio, 12, 31).DayNumber - ingreso.DayNumber + 1;
        return dias / 20;
    }

    /// <summary>Prorrateo por egreso: desde el 1/1 (o el ingreso, si fue ese año) hasta la baja, inclusive.</summary>
    public static int ProrrateoEgreso(DateOnly ingreso, DateOnly baja)
    {
        var inicio = ingreso > new DateOnly(baja.Year, 1, 1) ? ingreso : new DateOnly(baja.Year, 1, 1);
        if (baja < inicio) return 0;
        return (baja.DayNumber - inicio.DayNumber + 1) / 20;
    }

    /// <summary>Derecho teorico de un año.</summary>
    public static DerechoVacaciones Derecho(DateOnly ingreso, DateOnly? reconocida, int anio)
    {
        var baseFecha = reconocida ?? ingreso;
        int antig = AntiguedadAnios(baseFecha, new DateOnly(anio, 12, 31));
        if (ProrrateoIngreso(ingreso, anio) is int p) return new(p, antig, Prorrateo);
        bool exacto = baseFecha.Month == 12 && baseFecha.Day == 31;
        return new(DiasPorTramo(antig, exacto), antig, Tramo);
    }

    /// <summary>Dias habiles (lunes a viernes, sin feriados) entre desde y hasta, inclusive.</summary>
    public static int DiasHabiles(DateOnly desde, DateOnly hasta, Func<DateOnly, bool> esFeriado)
    {
        int n = 0;
        for (var d = desde; d <= hasta; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !esFeriado(d)) n++;
        return n;
    }

    /// <summary>Desglose por año (el mas viejo primero) para cubrir los dias pedidos. Faltante > 0 = no alcanza.</summary>
    public static (List<(int Anio, int Dias)> Detalle, int Faltante) ConsumirFifo(IReadOnlyDictionary<int, int> disponibles, int dias)
    {
        var detalle = new List<(int, int)>();
        int resta = dias;
        foreach (var (anio, disp) in disponibles.OrderBy(x => x.Key))
        {
            if (resta <= 0) break;
            if (disp <= 0) continue;
            int tomar = Math.Min(disp, resta);
            detalle.Add((anio, tomar));
            resta -= tomar;
        }
        return (detalle, Math.Max(0, resta));
    }
}
