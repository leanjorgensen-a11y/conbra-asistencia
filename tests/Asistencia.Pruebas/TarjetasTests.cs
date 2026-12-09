using Asistencia.Datos.Calculo;

namespace Asistencia.Pruebas;

public class TarjetasTests
{
    [Theory]
    [InlineData("0002460100", 2460100u)]
    [InlineData("2460100", 2460100u)]
    [InlineData("037,35268", 2460100u)]
    [InlineData("37,35268", 2460100u)]
    [InlineData("0002462472 037,37640", 2462472u)]
    [InlineData(" 093,62055 ", 6156903u)]
    [InlineData("0006156903", 6156903u)]
    public void Lee_los_dos_formatos_impresos(string impreso, uint esperado) => Assert.Equal(esperado, Tarjetas.Numero(impreso));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("300,1")]
    [InlineData("37,70000")]
    [InlineData("99999999")]
    public void Rechaza_numeros_invalidos(string impreso) => Assert.Null(Tarjetas.Numero(impreso));

    [Fact]
    public void Texto_como_viene_impreso() => Assert.Equal("0002460100 (037,35268)", Tarjetas.Texto(2460100));
}
