using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class PlanCopiasTests
{
    private static HashSet<int> S(params int[] n) => [.. n];
    private static PlanCopias.Enrolado E(int numero, string respaldos, bool admin = false) => new(numero, PlanCopias.Respaldos(respaldos), admin);

    [Theory]
    [InlineData(17, TipoPlantilla.Cara, 0)]
    [InlineData(11, TipoPlantilla.Tarjeta, 0)]
    [InlineData(15, TipoPlantilla.Clave, 0)]
    [InlineData(3, TipoPlantilla.Huella, 3)]
    public void Respaldo_y_plantilla_van_y_vuelven(int respaldo, string tipo, int indice)
    {
        Assert.Equal((tipo, indice), PlanCopias.Plantilla(respaldo));
        Assert.Equal(respaldo, PlanCopias.Respaldo(tipo, indice));
    }

    [Fact]
    public void Los_datos_asociados_de_la_cara_no_se_copian()
    {
        Assert.Null(PlanCopias.Plantilla(50));
        Assert.Null(PlanCopias.Plantilla(51));
    }

    [Fact]
    public void Faltantes_lee_lo_que_Asis_no_tiene_de_las_personas_activas()
    {
        var enrolados = new[] { E(100, "11,17,50,51"), E(200, "0,17"), E(300, "17"), E(1, "15", admin: true), E(6666, "15"), E(400, "17") };
        var activos = new Dictionary<int, int> { [100] = 1, [200] = 2, [300] = 3, [6666] = 9 }; // 400: baja o desconocido
        var enAsis = new Dictionary<int, IReadOnlySet<int>> { [1] = S(17), [3] = S(17, 11) };
        var f = PlanCopias.Faltantes(enrolados, activos, enAsis);
        Assert.Equal([new(1, 100, 11), new(2, 200, 0), new(2, 200, 17)], f);
    }

    [Fact]
    public void Faltantes_no_vuelve_a_leer_una_tarjeta_que_Asis_ya_maneja()
    {
        // Asis tiene una tarjeta (aunque sea otra o la haya quitado): manda Asis.
        var f = PlanCopias.Faltantes([E(100, "11,17")], new Dictionary<int, int> { [100] = 1 }, new Dictionary<int, IReadOnlySet<int>> { [1] = S(11, 17) });
        Assert.Empty(f);
    }

    [Fact]
    public void Faltantes_lee_la_clave_una_sola_vez()
    {
        var f = PlanCopias.Faltantes([E(100, "10,15")], new Dictionary<int, int> { [100] = 1 }, new Dictionary<int, IReadOnlySet<int>>());
        Assert.Single(f);
    }

    [Fact]
    public void AEscribir_copia_lo_que_el_reloj_no_tiene_y_no_se_pidio()
    {
        Assert.Equal([0, 17], PlanCopias.AEscribir(100, enReloj: S(11), enAsis: S(0, 11, 17, 15), yaPedidos: S(15), administrador: false));
    }

    [Fact]
    public void AEscribir_nunca_toca_administradores_ni_protegidos()
    {
        Assert.Empty(PlanCopias.AEscribir(100, S(), S(17), S(), administrador: true));
        Assert.Empty(PlanCopias.AEscribir(6666, S(), S(17), S(), administrador: false));
        Assert.Empty(PlanCopias.AEscribir(1, S(), S(17), S(), administrador: false));
    }

    [Fact]
    public void AEscribir_no_agrega_clave_si_el_reloj_ya_tiene_una_en_otro_respaldo()
    {
        Assert.Equal([17], PlanCopias.AEscribir(100, enReloj: S(10), enAsis: S(15, 17), yaPedidos: S(), administrador: false));
    }

    [Fact]
    public void Restaurar_escribe_lo_que_tenia_cada_activo_y_avisa_lo_que_falta()
    {
        var lista = new[] { E(100, "11,17,50"), E(200, "0,17"), E(300, "17"), E(1, "15", admin: true) };
        var activos = new Dictionary<int, int> { [100] = 1, [200] = 2 }; // 300 ya no esta activo: no se restaura
        var enAsis = new Dictionary<int, IReadOnlySet<int>> { [1] = S(11, 17), [2] = S(17) };
        var (pedidos, faltan) = PlanCopias.Restaurar(lista, activos, enAsis);
        Assert.Equal([new(1, 100, 11), new(1, 100, 17), new(2, 200, 17)], pedidos);
        var falta = Assert.Single(faltan);
        Assert.Equal((2, 200), (falta.EmpleadoId, falta.NumeroReloj));
        Assert.Equal([0], falta.SinCopia);
    }

    [Theory]
    [InlineData(400, 3, true)]    // reloj borrado
    [InlineData(400, 190, true)]
    [InlineData(400, 200, false)]
    [InlineData(400, 410, false)]
    [InlineData(10, 0, false)]    // reloj chico: no se puede saber
    [InlineData(0, 0, false)]
    public void Lista_casi_vacia_es_sospechosa(int anterior, int nueva, bool sospechosa)
    {
        Assert.Equal(sospechosa, PlanCopias.ListaSospechosa(anterior, nueva));
    }
}
