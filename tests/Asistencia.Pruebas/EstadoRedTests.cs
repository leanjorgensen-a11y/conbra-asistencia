using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class EstadoRedTests
{
    private static readonly DateTime T0 = new(2026, 11, 17, 10, 0, 0);
    private static Reloj R() => new() { Nombre = "x", Ip = "1.1.1.1" };

    [Fact]
    public void Un_ping_sin_respuesta_no_lo_marca_caido()
    {
        var r = R();
        var s = EstadoRed.Aplicar(r, new(0, null), true, 20, T0).Siguiente;
        var (sig, cayo, _, _) = EstadoRed.Aplicar(r, s, false, null, T0.AddMinutes(1));
        Assert.False(cayo);
        Assert.True(r.Responde);
        Assert.Equal(1, sig.Fallas);
    }

    [Fact]
    public void Dos_ciclos_sin_respuesta_lo_marcan_caido_desde_la_primera_falla()
    {
        var r = R();
        var s = EstadoRed.Aplicar(r, new(0, null), true, 20, T0).Siguiente;
        s = EstadoRed.Aplicar(r, s, false, null, T0.AddMinutes(1)).Siguiente;
        var (sig, cayo, _, desde) = EstadoRed.Aplicar(r, s, false, null, T0.AddMinutes(2));
        Assert.True(cayo);
        Assert.False(r.Responde);
        Assert.Equal(T0.AddMinutes(1), desde);
        Assert.Equal(T0.AddMinutes(1), r.RespondeDesde);
        // Sigue caido: no se abre otra caida.
        Assert.False(EstadoRed.Aplicar(r, sig, false, null, T0.AddMinutes(3)).Cayo);
    }

    [Fact]
    public void Al_responder_vuelve()
    {
        var r = R();
        r.Responde = false; r.RespondeDesde = T0;
        var (sig, _, volvio, _) = EstadoRed.Aplicar(r, new(5, T0), true, 35, T0.AddHours(2));
        Assert.True(volvio);
        Assert.True(r.Responde);
        Assert.Equal(T0.AddHours(2), r.RespondeDesde);
        Assert.Equal(0, sig.Fallas);
    }

    [Fact]
    public void Responde_pero_la_descarga_fallo_es_problema()
    {
        var r = R();
        r.Responde = true; r.DescargaDirecta = true; r.UltimaDescargaEn = T0.AddMinutes(-5); r.UltimaDescargaOk = false;
        Assert.Equal(EstadoRed.Problema, EstadoRed.Clasificar(r, T0, 4));
        r.UltimaDescargaOk = true;
        Assert.Equal(EstadoRed.Funciona, EstadoRed.Clasificar(r, T0, 4));
        r.Responde = false; r.RespondeDesde = T0.AddMinutes(-2);
        Assert.Equal(EstadoRed.Caido, EstadoRed.Clasificar(r, T0, 4));
    }

    [Fact]
    public void No_responde_al_ping_pero_descarga_bien_despues_funciona()
    {
        var r = R();
        r.Responde = false; r.RespondeDesde = T0.AddHours(-3); r.DescargaDirecta = true; r.UltimaDescargaEn = T0.AddMinutes(-10); r.UltimaDescargaOk = true;
        Assert.Equal(EstadoRed.Funciona, EstadoRed.Clasificar(r, T0, 4));
        Assert.True(EstadoRed.SinPing(r));
        r.UltimaDescargaEn = T0.AddHours(-4); // la ultima descarga buena es de antes de caerse
        Assert.Equal(EstadoRed.Caido, EstadoRed.Clasificar(r, T0, 4));
    }

    [Fact]
    public void Minutos_caido_recorta_al_periodo_y_cuenta_la_abierta_hasta_ahora()
    {
        var caidas = new[]
        {
            new RelojCaida { Desde = T0.AddDays(-8), Hasta = T0.AddDays(-7).AddHours(1) }, // 1 h dentro
            new RelojCaida { Desde = T0.AddMinutes(-30) },                                // abierta: 30 min
        };
        Assert.Equal(90, EstadoRed.MinutosCaido(caidas, T0.AddDays(-7), T0));
    }
}
