using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class AccesoAdminTests
{
    private static readonly DateTime Ahora = new(2026, 11, 12, 11, 0, 0);

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    public void NuevoPin_TieneLosDigitosYEsAceptable(int digitos)
    {
        for (int i = 0; i < 500; i++)
        {
            var pin = AccesoAdmin.NuevoPin(digitos);
            Assert.Equal(digitos, pin.Length);
            Assert.True(AccesoAdmin.EsPinAceptable(pin), pin);
        }
    }

    [Theory]
    [InlineData("1111", false)]
    [InlineData("1234", false)]
    [InlineData("4321", false)]
    [InlineData("0123", false)]
    [InlineData("123", false)]
    [InlineData("1234567", false)]
    [InlineData("12a4", false)]
    [InlineData("1235", true)]
    [InlineData("907311", true)]
    public void EsPinAceptable(string pin, bool esperado) => Assert.Equal(esperado, AccesoAdmin.EsPinAceptable(pin));

    private static RelojAcceso Acceso(string estado, DateTime? intento = null, int venceEnMin = 60) =>
        new() { Estado = estado, IntentoEn = intento, PedidoEn = Ahora.AddMinutes(-5), VenceEn = Ahora.AddMinutes(venceEnMin) };

    [Fact]
    public void Abriendo_SinIntentos_Abre() => Assert.Equal(AccesoAdmin.Abrir, AccesoAdmin.Tarea(Acceso(EstadoAcceso.Abriendo), Ahora));

    [Fact]
    public void Abriendo_ConIntentoReciente_Espera() =>
        Assert.Null(AccesoAdmin.Tarea(Acceso(EstadoAcceso.Abriendo, Ahora.AddMinutes(-1)), Ahora));

    [Fact]
    public void Abriendo_ConIntentoViejo_Reintenta() =>
        Assert.Equal(AccesoAdmin.Abrir, AccesoAdmin.Tarea(Acceso(EstadoAcceso.Abriendo, Ahora.AddMinutes(-3)), Ahora));

    [Fact]
    public void Abierto_SinVencer_NoHaceNada() => Assert.Null(AccesoAdmin.Tarea(Acceso(EstadoAcceso.Abierto, Ahora.AddMinutes(-30)), Ahora));

    [Fact]
    public void Abierto_Vencido_Cierra() =>
        Assert.Equal(AccesoAdmin.Cerrar, AccesoAdmin.Tarea(Acceso(EstadoAcceso.Abierto, Ahora.AddMinutes(-1), venceEnMin: 0), Ahora));

    [Fact]
    public void Cerrando_Cierra_YReintentaCadaDosMinutos()
    {
        Assert.Equal(AccesoAdmin.Cerrar, AccesoAdmin.Tarea(Acceso(EstadoAcceso.Cerrando), Ahora));
        Assert.Null(AccesoAdmin.Tarea(Acceso(EstadoAcceso.Cerrando, Ahora.AddMinutes(-1)), Ahora));
        Assert.Equal(AccesoAdmin.Cerrar, AccesoAdmin.Tarea(Acceso(EstadoAcceso.Cerrando, Ahora.AddMinutes(-2)), Ahora));
    }

    [Theory]
    [InlineData(EstadoAcceso.Cerrado)]
    [InlineData(EstadoAcceso.NoAbrio)]
    [InlineData(EstadoAcceso.Cancelado)]
    public void Terminados_NoHacenNada(string estado) => Assert.Null(AccesoAdmin.Tarea(Acceso(estado, venceEnMin: -10), Ahora));
}
