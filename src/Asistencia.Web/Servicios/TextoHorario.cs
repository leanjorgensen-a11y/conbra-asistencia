using Asistencia.Datos.Entidades;

namespace Asistencia.Web.Servicios;

/// <summary>Describe horarios y jornadas en palabras simples para la pantalla de configuracion.</summary>
public static class TextoHorario
{
    private static readonly string[] Dias = ["lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo"];

    public static string DiasSemana(string mascara)
    {
        var elegidos = Enumerable.Range(0, 7).Where(i => mascara.Length == 7 && mascara[i] == '1').ToList();
        if (elegidos.Count == 7) return "Todos los días";
        if (elegidos.Count == 0) return "Ningún día";
        // Rangos consecutivos: "lunes a viernes", "sábado"
        var partes = new List<string>();
        for (int i = 0; i < elegidos.Count; i++)
        {
            int ini = elegidos[i];
            while (i + 1 < elegidos.Count && elegidos[i + 1] == elegidos[i] + 1) i++;
            int fin = elegidos[i];
            partes.Add(fin == ini ? Dias[ini] : fin == ini + 1 ? $"{Dias[ini]} y {Dias[fin]}" : $"{Dias[ini]} a {Dias[fin]}");
        }
        var texto = string.Join(", ", partes);
        return char.ToUpper(texto[0]) + texto[1..];
    }

    /// <summary>Minutos desde la medianoche del dia de la jornada; negativos = dia anterior, 1440 o mas = dia siguiente.</summary>
    public static string Hora(int? minutos)
    {
        if (minutos == null) return "";
        int m = minutos.Value;
        var t = HoraDelDia(m);
        return m >= 1440 ? t + " del día siguiente" : m < 0 ? t + " del día anterior" : t;
    }

    /// <summary>Solo la hora del reloj ("06:00"), sin indicar el dia.</summary>
    public static string HoraDelDia(int minutos)
    {
        int m = ((minutos % 1440) + 1440) % 1440;
        return $"{m / 60:00}:{m % 60:00}";
    }

    /// <summary>"Hs Extras 50" -> "extras al 50 %"; "Hs Normales" -> "normales".</summary>
    private static string Concepto(string etiqueta)
    {
        var t = etiqueta.Replace("Hs ", "", StringComparison.OrdinalIgnoreCase).Trim().ToLowerInvariant();
        return System.Text.RegularExpressions.Regex.Replace(t, @"extras (\d+)", "extras al $1 %");
    }

    /// <summary>"Hs Extras 50" -> "al 50"; "Hs Normales" -> "normales"; "Hs Extras Feriado" -> "feriado".</summary>
    public static string Corto(string etiqueta)
    {
        var t = etiqueta.Replace("Hs ", "", StringComparison.OrdinalIgnoreCase).Trim();
        var m = System.Text.RegularExpressions.Regex.Match(t, @"^Extras (\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return "al " + m.Groups[1].Value;
        return t.Replace("Extras ", "", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
    }

    public static string Duracion(int minutos) =>
        minutos % 60 == 0 ? $"{minutos / 60} h" : $"{minutos / 60} h {minutos % 60} min";

    public static string Jornada(Jornada j, IReadOnlyDictionary<int, Concepto> conceptos)
    {
        string C(int? id) => id != null && conceptos.TryGetValue(id.Value, out var c) ? Concepto(c.Etiqueta) : "normales";
        var cuando = j.DiasCiclo != null ? $"Durante {j.DiasCiclo} días seguidos" : DiasSemana(j.DiasSemana);

        if (j.Concepto1Id != null)
        {
            var partes = new List<string>();
            if (j.Concepto1Id != null && j.Cantidad1 > 0) partes.Add($"las primeras {Duracion(j.Cantidad1.Value)} son {C(j.Concepto1Id)}");
            if (j.Concepto2Id != null && j.Cantidad2 > 0) partes.Add($"las siguientes {Duracion(j.Cantidad2.Value)}, {C(j.Concepto2Id)}");
            if (j.Concepto3Id != null && j.Cantidad3 > 0) partes.Add($"después, hasta {Duracion(j.Cantidad3.Value)} más, {C(j.Concepto3Id)}");
            return $"{cuando}: horario libre; {string.Join("; ", partes)}.";
        }
        if (j.Entrada1 == null)
            return j.ConceptoDespuesId == null && j.ConceptoAntesId == null
                ? $"{cuando}: franco."
                : $"{cuando}: franco; si trabaja, se paga como {C(j.ConceptoDespuesId ?? j.ConceptoAntesId)}.";

        var texto = $"{cuando}: de {Hora(j.Entrada1)} a {Hora(j.Salida1)}";
        if (j.Entrada2 != null) texto += $" y de {Hora(j.Entrada2)} a {Hora(j.Salida2)}";
        var extras = new List<string>();
        if (j.ConceptoAntesId != null) extras.Add($"antes de entrar: {C(j.ConceptoAntesId)}");
        if (j.ConceptoDespuesId != null) extras.Add($"después de salir: {C(j.ConceptoDespuesId)}");
        return texto + (extras.Count > 0 ? $" ({string.Join("; ", extras)})." : ".");
    }

    public static string Tipo(Horario h) => (h.Tipo switch
    {
        TipoHorario.Flexible when h.PausaDescuento == DescuentoPausa.SinControl => "Flexible (de la primera a la última fichada, el almuerzo no se descuenta)",
        TipoHorario.Flexible => "Flexible (cuenta horas trabajadas)",
        TipoHorario.Corrido => "Horario corrido",
        TipoHorario.Partido => "Horario partido",
        _ => h.Tipo,
    }) + (h.Rotativo ? $", rotativo cada {h.DiasDelCiclo} días" : "");
}
