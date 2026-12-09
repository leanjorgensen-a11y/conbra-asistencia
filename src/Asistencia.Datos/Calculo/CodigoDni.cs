using System.Globalization;
using System.Text.RegularExpressions;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Lectura del codigo de barras (PDF417) del DNI argentino, tal como lo escribe un lector usado como teclado.
/// DNI tarjeta (2009 en adelante): tramite@APELLIDO@NOMBRES@SEXO@DNI@EJEMPLAR@NACIMIENTO@EMISION[@CUIL]
///   (el ultimo campo, si esta, son los 2 primeros digitos y el ultimo del CUIL: "209" = 20-DNI-9).
/// DNI libreta (anterior): @DNI@EJEMPLAR@...@APELLIDO@NOMBRES@NACIONALIDAD@NACIMIENTO@SEXO@...
/// Con el teclado de Windows en español, algunos lectores escriben " en lugar de @: se aceptan los dos.
/// </summary>
public static partial class CodigoDni
{
    public sealed record Datos(string Apellido, string Nombre, string Sexo, string Documento, DateOnly? Nacimiento, string? Cuil);

    /// <summary>Parece un codigo de DNI (para distinguirlo de lo que se escribe a mano en un campo).</summary>
    public static bool Parece(string? texto) => texto != null && texto.Count(c => c is '@' or '"') >= 5;

    public static Datos? Leer(string? texto)
    {
        if (!Parece(texto)) return null;
        var p = texto!.Trim().Replace('"', '@').Split('@').Select(x => x.Trim()).ToArray();
        // Libreta: empieza con @ y el numero esta en el segundo campo.
        if (p.Length >= 9 && p[0] == "" && Numero(p[1]) is string dniViejo && Sexo(p[8]) is string sexoViejo)
            return Armar(p[4], p[5], sexoViejo, dniViejo, Fecha(p[7]), null);
        if (p.Length >= 8 && Regex.IsMatch(p[0], @"^\d+$") && Numero(p[4]) is string dni && Sexo(p[3]) is string sexo)
            return Armar(p[1], p[2], sexo, dni, Fecha(p[6]), p.Length >= 9 ? p[8] : null);
        return null;
    }

    private static Datos? Armar(string apellido, string nombre, string sexo, string dni, DateOnly? nacimiento, string? cuil3)
    {
        if (apellido == "" || nombre == "") return null;
        string? cuil = null;
        if (cuil3 != null && Regex.IsMatch(cuil3, @"^\d{3}$"))
        {
            var d = cuil3[..2] + dni.PadLeft(8, '0') + cuil3[2];
            if (Valido(d)) cuil = d;
        }
        cuil ??= Calcular(dni, sexo);
        return new Datos(Espacios(apellido), Espacios(nombre), sexo, dni, nacimiento, cuil == null ? null : $"{cuil[..2]}-{cuil[2..10]}-{cuil[10]}");
    }

    /// <summary>
    /// CUIL que corresponde al DNI segun el sexo (como lo asigna ANSES): 20 o 27 y, si el verificador da 10, 23 con 9 o 4.
    /// Sin sexo masculino o femenino no se puede saber (null). Devuelve los 11 digitos sin guiones.
    /// </summary>
    public static string? Calcular(string dni, string sexo)
    {
        var prefijo = sexo switch { "M" => "20", "F" => "27", _ => null };
        if (prefijo == null || dni.Length > 8) return null;
        var d = prefijo + dni.PadLeft(8, '0');
        int v = Verificador(d);
        if (v == 10) return "23" + dni.PadLeft(8, '0') + (sexo == "M" ? "9" : "4");
        return d + (v == 11 ? 0 : v);
    }

    private static int Verificador(string diez)
    {
        int[] pesos = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        return 11 - pesos.Select((x, i) => x * (diez[i] - '0')).Sum() % 11;
    }

    private static bool Valido(string d)
    {
        int v = Verificador(d[..10]);
        return (v == 11 ? 0 : v == 10 ? 9 : v) == d[10] - '0';
    }

    private static string? Numero(string s)
    {
        var d = s.TrimStart('0', ' ');
        return Regex.IsMatch(d, @"^\d{6,8}$") ? d : null;
    }

    private static string? Sexo(string s) => s.ToUpperInvariant() switch { "M" => "M", "F" => "F", "X" => "X", _ => null };

    /// <summary>dd/mm/aaaa; con otros teclados la barra puede llegar como otro signo.</summary>
    private static DateOnly? Fecha(string s)
    {
        var m = Regex.Match(s, @"^(\d{2})\D(\d{2})\D(\d{4})$");
        return m.Success && DateOnly.TryParseExact($"{m.Groups[1]}/{m.Groups[2]}/{m.Groups[3]}", "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;
    }

    private static string Espacios(string s) => Regex.Replace(s, @"\s+", " ").ToUpperInvariant();
}
