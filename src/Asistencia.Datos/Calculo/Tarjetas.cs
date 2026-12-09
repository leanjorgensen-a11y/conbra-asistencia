using System.Globalization;
using System.Text.RegularExpressions;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Numero de las tarjetas de proximidad (125 kHz). Vienen impresas con dos formatos: "0002460100 037,35268". El reloj usa el
/// numero largo (2460100 = 37 x 65536 + 35268); el corto es el mismo numero partido en sitio y codigo.
/// Probado el 19/10/2026 en el reloj de prueba con tarjetas Anviz.
/// </summary>
public static partial class Tarjetas
{
    /// <summary>El numero que se graba en el reloj, a partir de lo que se lee en la tarjeta (cualquiera de los dos formatos). Null si no es valido.</summary>
    public static uint? Numero(string? impreso)
    {
        if (string.IsNullOrWhiteSpace(impreso)) return null;
        var t = impreso.Trim();
        var corto = Corto().Match(t);
        if (corto.Success)
        {
            var sitio = uint.Parse(corto.Groups[1].Value, CultureInfo.InvariantCulture);
            var codigo = uint.Parse(corto.Groups[2].Value, CultureInfo.InvariantCulture);
            return sitio <= 255 && codigo <= 65535 && sitio * 65536 + codigo > 0 ? sitio * 65536 + codigo : null;
        }
        // El largo, con o sin ceros adelante. Si pegan los dos ("0002460100 037,35268"), se toma el primero.
        var largo = Largo().Match(t);
        return largo.Success && uint.TryParse(largo.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= 16777215 ? n : null;
    }

    /// <summary>Como se imprime: "0002460100 (037,35268)".</summary>
    public static string Texto(uint numero) => $"{numero:D10} ({numero / 65536:D3},{numero % 65536:D5})";

    [GeneratedRegex(@"^(\d{1,3})\s*[,.]\s*(\d{1,5})$")]
    private static partial Regex Corto();
    [GeneratedRegex(@"^(\d{1,10})(\s+\d{1,3}\s*,\s*\d{1,5})?$")]
    private static partial Regex Largo();
}
