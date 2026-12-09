using System.IO.Compression;
using System.Xml.Linq;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Lee las hojas de un .xlsx como filas de texto (sin librerias: el formato es un zip con XML). Alcanza para planillas
/// simples: textos (compartidos o en linea), numeros y booleanos. Las fechas como numero se convierten a dd/MM/yyyy si la
/// columna lo pide (ver Fecha).
/// </summary>
public static class LectorXlsx
{
    static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static List<List<string>> LeerTodas(Stream archivo)
    {
        using var zip = new ZipArchive(archivo, ZipArchiveMode.Read);
        XDocument? Doc(string ruta) => zip.GetEntry(ruta) is { } e ? XDocument.Load(e.Open()) : null;
        var compartidos = Doc("xl/sharedStrings.xml")?.Root?.Elements(M + "si").Select(si => string.Concat(si.Descendants(M + "t").Select(t => t.Value))).ToList() ?? [];
        var libro = Doc("xl/workbook.xml") ?? throw new InvalidDataException("No es un archivo de Excel (.xlsx).");
        var rels = Doc("xl/_rels/workbook.xml.rels")?.Root?.Elements(Rel + "Relationship").ToDictionary(r => (string)r.Attribute("Id")!, r => (string)r.Attribute("Target")!) ?? [];
        var filas = new List<List<string>>();
        foreach (var hoja in libro.Descendants(M + "sheet"))
        {
            var destino = rels.GetValueOrDefault((string?)hoja.Attribute(R + "id") ?? "");
            if (destino == null) continue;
            var ruta = destino.StartsWith('/') ? destino.TrimStart('/') : "xl/" + destino;
            var doc = Doc(ruta);
            if (doc == null) continue;
            foreach (var fila in doc.Descendants(M + "row"))
            {
                var valores = new List<string>();
                foreach (var celda in fila.Elements(M + "c"))
                {
                    int col = Columna((string?)celda.Attribute("r"));
                    while (col >= 0 && valores.Count < col) valores.Add("");
                    var tipo = (string?)celda.Attribute("t");
                    var v = celda.Element(M + "v")?.Value;
                    string texto = tipo switch
                    {
                        "s" => int.TryParse(v, out var i) && i < compartidos.Count ? compartidos[i] : "",
                        "inlineStr" => string.Concat(celda.Descendants(M + "t").Select(t => t.Value)),
                        "b" => v == "1" ? "VERDADERO" : "FALSO",
                        _ => v ?? "",
                    };
                    valores.Add(texto.Trim());
                }
                filas.Add(valores);
            }
        }
        return filas;
    }

    /// <summary>"C7" -> 2 (columna empezando en 0).</summary>
    static int Columna(string? referencia)
    {
        if (string.IsNullOrEmpty(referencia)) return -1;
        int n = 0;
        foreach (var ch in referencia.TakeWhile(char.IsLetter)) n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        return n - 1;
    }

    /// <summary>Fecha de una celda: dd/MM/yyyy, yyyy-MM-dd (con hora o sin), o el numero de serie de Excel. "NULL" o vacio: null.</summary>
    public static DateOnly? Fecha(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var s = texto.Trim();
        string[] formatos = ["d/M/yyyy", "dd/MM/yyyy", "d/M/yy", "yyyy-MM-dd", "d-M-yyyy"];
        if (DateOnly.TryParseExact(s, formatos, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var f)) return f;
        // "2026-08-01 00:00:00.000" (exportaciones de SQL Server): vale la fecha.
        if (s.Length > 10 && s[4] == '-' && s[7] == '-' && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out f)) return f;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var serie) && serie > 18000 && serie < 73000)
            return DateOnly.FromDateTime(new DateTime(1899, 12, 30).AddDays(Math.Floor(serie)));
        return null;
    }
}
