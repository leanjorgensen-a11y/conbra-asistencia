using Asistencia.Datos.Calculo;

namespace Asistencia.Pruebas;

/// <summary>Las mismas reglas que central_lib.php de Bragatex RRHH.</summary>
public class CalculoVacacionesTests
{
    static DateOnly D(string s) => DateOnly.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(0, false, 10)]
    [InlineData(5, true, 10)]   // justo 5 años al 31/12: todavia no supera el tramo
    [InlineData(5, false, 15)]  // 5 años y dias: supera
    [InlineData(10, false, 20)]
    [InlineData(20, true, 20)]
    [InlineData(21, false, 25)]
    public void Tramos_por_antiguedad(int antig, bool exacto, int dias) => Assert.Equal(dias, CalculoVacaciones.DiasPorTramo(antig, exacto));

    [Fact]
    public void Primer_anio_prorrateado_si_entro_desde_julio()
    {
        // 01/08 al 31/12 = 153 dias corridos -> 7 dias
        var d = CalculoVacaciones.Derecho(D("2026-08-01"), null, 2026);
        Assert.Equal((7, CalculoVacaciones.Prorrateo), (d.Dias, d.Tipo));
        // Entro en marzo: año completo por tramo
        d = CalculoVacaciones.Derecho(D("2026-03-10"), null, 2026);
        Assert.Equal((10, CalculoVacaciones.Tramo), (d.Dias, d.Tipo));
    }

    [Fact]
    public void Antiguedad_desde_la_fecha_reconocida()
    {
        // Ingreso 2020 pero reconocida desde 2012: al 31/12/2026 son 14 años -> 20 dias
        var d = CalculoVacaciones.Derecho(D("2020-02-01"), D("2012-05-01"), 2026);
        Assert.Equal((20, 14), (d.Dias, d.AntiguedadAnios));
    }

    [Fact]
    public void Egreso_un_dia_cada_veinte()
    {
        Assert.Equal(9, CalculoVacaciones.ProrrateoEgreso(D("2015-01-01"), D("2026-06-30"))); // 181 dias
        Assert.Equal(1, CalculoVacaciones.ProrrateoEgreso(D("2026-05-01"), D("2026-05-25"))); // 25 dias desde el ingreso
    }

    [Fact]
    public void Dias_habiles_sin_fin_de_semana_ni_feriados()
    {
        // Lunes 12/10/2026 feriado: del lunes 12 al viernes 16 hay 4 habiles; con el fin de semana siguiente, igual
        Assert.Equal(4, CalculoVacaciones.DiasHabiles(D("2026-10-12"), D("2026-10-18"), f => f == D("2026-10-12")));
    }

    [Fact]
    public void Se_descuenta_del_anio_mas_viejo_primero()
    {
        var (detalle, faltante) = CalculoVacaciones.ConsumirFifo(new Dictionary<int, int> { [2026] = 15, [2025] = 3, [2024] = 0 }, 10);
        Assert.Equal([(2025, 3), (2026, 7)], detalle);
        Assert.Equal(0, faltante);
        (_, faltante) = CalculoVacaciones.ConsumirFifo(new Dictionary<int, int> { [2026] = 5 }, 8);
        Assert.Equal(3, faltante);
    }
}
