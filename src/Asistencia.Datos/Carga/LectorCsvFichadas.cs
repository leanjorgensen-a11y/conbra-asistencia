using System.Globalization;
using System.Text;

namespace Asistencia.Datos.Carga;

public sealed record FilaFichada(int NumeroLinea, string Ip, int Equipo, int UsuarioIdRaw, DateTime FechaHora,
    int ModoVerificacionRaw, int TmachineRaw, int EmachineRaw);

public sealed record FilaRechazada(int NumeroLinea, string Linea, string Motivo);

public sealed class ContenidoCsv
{
    public List<FilaFichada> Filas { get; } = [];
    public List<FilaRechazada> Rechazadas { get; } = [];
    public int FilasLeidas => Filas.Count + Rechazadas.Count;
}

/// <summary>
/// Lee el CSV de LectorHF19N (UTF-8 con BOM, separador ';', con cabecera).
/// No descarta nada en silencio: lo que no se puede interpretar queda como rechazado.
/// </summary>
public static class LectorCsvFichadas
{
    public static readonly string[] Cabecera =
    [
        "equipo_configurado", "ip", "usuario_id_raw", "fecha_hora_reloj", "fecha_valida",
        "modo_verificacion_raw", "tmachine_raw", "emachine_raw",
        "anio", "mes", "dia", "hora", "minuto", "segundo",
    ];

    public static ContenidoCsv Leer(Stream stream)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        var cabecera = reader.ReadLine() ?? throw new FormatException("El archivo esta vacio.");
        if (!cabecera.Trim().Split(';').SequenceEqual(Cabecera))
            throw new FormatException("La cabecera no corresponde al formato de LectorHF19N: " + cabecera);

        var contenido = new ContenidoCsv();
        int numero = 1;
        while (reader.ReadLine() is { } linea)
        {
            numero++;
            if (linea.Length == 0) continue;
            var motivo = Interpretar(linea, numero, out var fila);
            if (fila != null) contenido.Filas.Add(fila);
            else contenido.Rechazadas.Add(new FilaRechazada(numero, linea, motivo!));
        }
        return contenido;
    }

    private static string? Interpretar(string linea, int numero, out FilaFichada? fila)
    {
        fila = null;
        var c = linea.Split(';');
        if (c.Length != Cabecera.Length) return $"Se esperaban {Cabecera.Length} columnas y hay {c.Length}.";

        if (!Entero(c[0], out var equipo)) return "equipo_configurado no numerico.";
        if (!Entero(c[2], out var usuario)) return "usuario_id_raw no numerico.";
        if (!Entero(c[5], out var modo)) return "modo_verificacion_raw no numerico.";
        if (!Entero(c[6], out var tmachine)) return "tmachine_raw no numerico.";
        if (!Entero(c[7], out var emachine)) return "emachine_raw no numerico.";
        if (c[4] != "1") return "El lector marco la fecha como invalida (fecha_valida=" + c[4] + ").";
        if (!DateTime.TryParseExact(c[3], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var fechaHora))
            return "fecha_hora_reloj con formato inesperado.";

        fila = new FilaFichada(numero, c[1], equipo, usuario, fechaHora, modo, tmachine, emachine);
        return null;
    }

    private static bool Entero(string s, out int valor) =>
        int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out valor);
}
