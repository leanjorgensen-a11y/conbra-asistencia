using System.Text.RegularExpressions;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Lee horas y duraciones escritas a mano ("7", "7:30", "07.30", "730") y ubica cada hora de una jornada
/// respecto de la anterior: una salida mas temprano que la entrada es del dia siguiente (turno noche).
/// Las horas quedan en minutos desde la medianoche del dia de la jornada, como en Cronos.
/// </summary>
public static partial class HorasTexto
{
    [GeneratedRegex(@"^(\d{1,2})(?:[:.,h](\d{2}))?$")]
    private static partial Regex HoraConSeparador();

    /// <summary>Hora del dia, de 00:00 a 23:59 (24:00 se toma como 00:00). Vacio = sin valor.</summary>
    public static bool TryHora(string? texto, out int? minutos)
    {
        minutos = null;
        var t = texto?.Trim().ToLowerInvariant().Replace(" ", "") ?? "";
        if (t.Length == 0) return true;
        if (t.EndsWith("hs")) t = t[..^2]; else if (t.EndsWith('h')) t = t[..^1];
        int h, m = 0;
        if (t.Length is 3 or 4 && t.All(char.IsDigit)) { h = int.Parse(t[..^2]); m = int.Parse(t[^2..]); } // 730, 0730
        else
        {
            var r = HoraConSeparador().Match(t);
            if (!r.Success) return false;
            h = int.Parse(r.Groups[1].Value);
            if (r.Groups[2].Success) m = int.Parse(r.Groups[2].Value);
        }
        if (h == 24 && m == 0) h = 0;
        if (h > 23 || m > 59) return false;
        minutos = h * 60 + m;
        return true;
    }

    /// <summary>Duracion: "8" (horas), "8:30", "1:00". Vacio = sin valor.</summary>
    public static bool TryDuracion(string? texto, out int? minutos)
    {
        minutos = null;
        var t = texto?.Trim().ToLowerInvariant().Replace(" ", "") ?? "";
        if (t.Length == 0) return true;
        if (t.EndsWith("hs")) t = t[..^2]; else if (t.EndsWith('h')) t = t[..^1];
        var r = HoraConSeparador().Match(t);
        if (!r.Success) return false;
        int h = int.Parse(r.Groups[1].Value), m = r.Groups[2].Success ? int.Parse(r.Groups[2].Value) : 0;
        if (m > 59) return false;
        minutos = h * 60 + m;
        return true;
    }

    /// <summary>Ubica una hora en o despues de la referencia (pasa al dia siguiente si hace falta).</summary>
    public static int? Despues(int? hora, int? referencia)
    {
        if (hora is not int h || referencia is not int r) return hora;
        while (h < r) h += 1440;
        return h;
    }

    /// <summary>Ubica una hora en o antes de la referencia (pasa al dia anterior si hace falta).</summary>
    public static int? Antes(int? hora, int? referencia)
    {
        if (hora is not int h || referencia is not int r) return hora;
        while (h > r) h -= 1440;
        return h;
    }

    /// <summary>"06:00" para mostrar en un campo, sin indicar el dia.</summary>
    public static string Mostrar(int? minutos)
    {
        if (minutos is not int m) return "";
        m = ((m % 1440) + 1440) % 1440;
        return $"{m / 60:00}:{m % 60:00}";
    }

    public static string MostrarDuracion(int? minutos) => minutos is int m ? $"{m / 60}:{m % 60:00}" : "";
}
