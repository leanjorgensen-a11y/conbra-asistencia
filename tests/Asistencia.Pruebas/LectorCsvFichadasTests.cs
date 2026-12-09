using System.Text;
using Asistencia.Datos.Carga;

namespace Asistencia.Pruebas;

public class LectorCsvFichadasTests
{
    private const string Cabecera =
        "equipo_configurado;ip;usuario_id_raw;fecha_hora_reloj;fecha_valida;modo_verificacion_raw;tmachine_raw;emachine_raw;anio;mes;dia;hora;minuto;segundo";

    private static ContenidoCsv Leer(params string[] lineas)
    {
        // Igual que el lector: UTF-8 con BOM y CRLF.
        var texto = string.Join("\r\n", [Cabecera, .. lineas]) + "\r\n";
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(texto)).ToArray();
        return LectorCsvFichadas.Leer(new MemoryStream(bytes));
    }

    [Fact]
    public void Lee_fila_valida_conservando_valores_raw()
    {
        var c = Leer("1;192.168.1.220;1781;2026-01-28 14:28:07;1;409;-1;1;2026;1;28;14;28;7");

        var f = Assert.Single(c.Filas);
        Assert.Equal(1781, f.UsuarioIdRaw);
        Assert.Equal(new DateTime(2026, 1, 28, 14, 28, 7), f.FechaHora);
        Assert.Equal(DateTimeKind.Unspecified, f.FechaHora.Kind);
        Assert.Equal(409, f.ModoVerificacionRaw);
        Assert.Equal(-1, f.TmachineRaw);
        Assert.Equal(1, f.Equipo);
        Assert.Equal("192.168.1.220", f.Ip);
        Assert.Equal(2, f.NumeroLinea);
    }

    [Fact]
    public void Conserva_duplicados_para_que_los_resuelva_la_base()
    {
        var linea = "1;192.168.1.220;747;2026-01-28 14:28:16;1;436;-1;1;2026;1;28;14;28;16";
        var c = Leer(linea, linea);
        Assert.Equal(2, c.Filas.Count);
    }

    [Fact]
    public void Fecha_invalida_y_lineas_mal_formadas_quedan_rechazadas()
    {
        var c = Leer(
            "1;192.168.1.220;99;0000-00-00 00:00:00;0;409;1;1;0;0;0;0;0;0",
            "1;192.168.1.220;abc;2026-01-28 14:28:16;1;436;-1;1;2026;1;28;14;28;16",
            "1;192.168.1.220;5");

        Assert.Empty(c.Filas);
        Assert.Equal(3, c.Rechazadas.Count);
        Assert.Equal(3, c.FilasLeidas);
        Assert.Contains("fecha_valida=0", c.Rechazadas[0].Motivo);
    }

    [Fact]
    public void Cabecera_distinta_detiene_la_importacion()
    {
        var bytes = Encoding.UTF8.GetBytes("otra;cabecera\r\n1;2\r\n");
        Assert.Throws<FormatException>(() => LectorCsvFichadas.Leer(new MemoryStream(bytes)));
    }
}
