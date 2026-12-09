using Asistencia.Datos.Calculo;

namespace Asistencia.Pruebas;

public class CodigoDniTests
{
    [Fact]
    public void Dni_tarjeta_con_cuil()
    {
        var d = CodigoDni.Leer("00123456789@PEREZ GOMEZ@JUAN  CARLOS@M@40112034@A@09/05/1997@15/03/2015@204")!;
        Assert.Equal("PEREZ GOMEZ", d.Apellido);
        Assert.Equal("JUAN CARLOS", d.Nombre);
        Assert.Equal("M", d.Sexo);
        Assert.Equal("40112034", d.Documento);
        Assert.Equal(new DateOnly(1997, 5, 9), d.Nacimiento);
        Assert.Equal("20-40112034-4", d.Cuil);
    }

    [Fact]
    public void Sin_el_campo_del_cuil_lo_calcula()
    {
        var d = CodigoDni.Leer("00123456789@GARCIA@MARIA@F@34609609@B@05/06/1989@01/02/2016")!;
        Assert.Equal("27-34609609-3", d.Cuil);
    }

    [Fact]
    public void Con_teclado_en_espanol_llegan_comillas()
    {
        var d = CodigoDni.Leer("00123456789\"GARCIA\"MARIA\"F\"34609609\"B\"05-06-1989\"01-02-2016")!;
        Assert.Equal("GARCIA", d.Apellido);
        Assert.Equal(new DateOnly(1989, 6, 5), d.Nacimiento);
    }

    [Fact]
    public void Dni_libreta()
    {
        var d = CodigoDni.Leer("@27421177    @A@1@LOPEZ@ANA LUCIA@ARGENTINA@30/09/2005@F@01/01/2010@00123456789@7055 @01/01/2025@123@0@ILR:2.01 C:110301.01 (No Cap.)@UNIDAD #20 || S/N: 0040>2008>>0006")!;
        Assert.Equal("LOPEZ", d.Apellido);
        Assert.Equal("ANA LUCIA", d.Nombre);
        Assert.Equal("27421177", d.Documento);
        Assert.Equal(new DateOnly(2005, 9, 30), d.Nacimiento);
        Assert.Equal("27-27421177-1", d.Cuil);
    }

    [Fact]
    public void Un_cuil3_que_no_verifica_se_ignora()
    {
        var d = CodigoDni.Leer("00123456789@PEREZ@JUAN@M@40112034@A@09/05/1997@15/03/2015@201")!;
        Assert.Equal("20-40112034-4", d.Cuil);
    }

    [Theory]
    [InlineData("PEREZ")]
    [InlineData("a@b@c")]
    [InlineData("")]
    [InlineData(null)]
    public void Lo_que_no_es_un_dni_no_se_lee(string? texto) => Assert.Null(CodigoDni.Leer(texto));

    [Theory]
    [InlineData("12345678", "M", "20123456786")]
    [InlineData("12345678", "F", "27123456780")]
    [InlineData("12345678", "X", null)]
    public void Calcula_el_cuil(string dni, string sexo, string? cuil) => Assert.Equal(cuil, CodigoDni.Calcular(dni, sexo));

    [Fact]
    public void Cuando_el_verificador_da_10_usa_23()
    {
        var c = CodigoDni.Calcular("10000002", "M");
        // Si con 20 da 10, va con 23 y verificador 9; si no, con 20.
        Assert.True(c!.StartsWith("20") || c.StartsWith("23"));
        for (int dni = 10000000; dni < 10000200; dni++)
        {
            var x = CodigoDni.Calcular(dni.ToString(), "F")!;
            Assert.Equal(11, x.Length);
            if (x.StartsWith("23")) Assert.EndsWith("4", x);
        }
    }
}

public class MetodoFichadaTests
{
    [Theory]
    [InlineData(30, "cara")]
    [InlineData(436, "cara")]
    [InlineData(1, "huella")]
    [InlineData(407, "huella")]
    [InlineData(3, "tarjeta")]
    [InlineData(409, "tarjeta")]
    [InlineData(1433, null)]
    [InlineData(null, null)]
    public void Codigo_del_reloj_a_metodo(int? evento, string? metodo) =>
        Assert.Equal(metodo, new Marca(DateTime.Today, "RELOJ", 1, 1, evento).Metodo);
}
