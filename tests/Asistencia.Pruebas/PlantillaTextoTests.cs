using Asistencia.Datos.Carga;

namespace Asistencia.Pruebas;

public class PlantillaTextoTests
{
    [Fact]
    public void LeeLosValoresTerminadosEnMas()
    {
        Assert.Equal([12, -3, 0, 2147483647, -2147483648], PlantillaTexto.Valores("12+-3+0+2147483647+-2147483648+"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12+abc+")]
    [InlineData("99999999999+")]
    public void RechazaLoQueNoSonEnteros(string? texto) => Assert.Null(PlantillaTexto.Valores(texto));

    [Fact]
    public void IdaYVueltaABytes()
    {
        int[] valores = [1, -1, 256, int.MinValue];
        var bytes = PlantillaTexto.ABytes(valores);
        Assert.Equal(16, bytes.Length);
        Assert.Equal([1, 0, 0, 0], bytes[..4]);
        Assert.Equal(valores, PlantillaTexto.AValores(bytes));
    }
}
