using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class PlanBloqueosTests
{
    private static HashSet<int> S(params int[] n) => [.. n];

    [Fact]
    public void Bloquea_solo_a_las_bajas_que_siguen_enroladas_y_no_estan_bloqueadas()
    {
        var p = PlanBloqueos.Calcular(enrolados: S(1, 10, 20, 30), bajas: S(20, 30, 40), sancionados: S(), activos: S(10), bloqueados: S(30));
        Assert.Equal([new PlanBloqueos.Pedido(20, false)], p);
    }

    [Fact]
    public void Habilita_a_quien_estaba_bloqueado_y_se_reactivo()
    {
        var p = PlanBloqueos.Calcular(enrolados: S(10, 20), bajas: S(20), sancionados: S(), activos: S(10), bloqueados: S(10, 20));
        Assert.Equal([new PlanBloqueos.Pedido(10, true)], p);
    }

    [Fact]
    public void No_toca_numeros_que_no_son_de_nadie_en_Asis()
    {
        // 1 = administrador del reloj; 99 bloqueado y despues borrado de Asis: no se habilita.
        var p = PlanBloqueos.Calcular(enrolados: S(1, 99), bajas: S(), sancionados: S(), activos: S(), bloqueados: S(99));
        Assert.Empty(p);
    }

    [Fact]
    public void Sancionado_activo_se_bloquea_y_se_habilita_al_terminar()
    {
        var p = PlanBloqueos.Calcular(enrolados: S(3060), bajas: S(), sancionados: S(3060), activos: S(3060), bloqueados: S());
        Assert.Equal([new PlanBloqueos.Pedido(3060, false)], p);
        // Bloqueado y con la sancion vigente: no se toca.
        Assert.Empty(PlanBloqueos.Calcular(S(3060), S(), S(3060), S(3060), S(3060)));
        // Termino la sancion: se habilita.
        Assert.Equal([new PlanBloqueos.Pedido(3060, true)], PlanBloqueos.Calcular(S(3060), S(), S(), S(3060), S(3060)));
    }

    [Fact]
    public void Desconocido_se_inhabilita_y_los_protegidos_nunca()
    {
        var p = PlanBloqueos.Calcular(enrolados: S(1, 6666, 4, 10), bajas: S(), sancionados: S(), activos: S(10), bloqueados: S(), desconocidos: S(1, 6666, 4));
        Assert.Equal([new PlanBloqueos.Pedido(4, false)], p);
        // Si despues se da de alta en Asis con ese numero, se habilita.
        Assert.Equal([new PlanBloqueos.Pedido(4, true)], PlanBloqueos.Calcular(S(4), S(), S(), S(4), S(4), S()));
    }

    [Fact]
    public void Se_borra_a_los_90_dias()
    {
        var b = new PlanBloqueos.Bloqueado(4, new DateTime(2026, 10, 19, 3, 0, 0));
        Assert.Equal(new DateOnly(2027, 1, 17), PlanBloqueos.SeBorraEl(b, esBaja: false, null, esDesconocido: true, porBaja: false));
        // Baja vieja: 90 dias desde la baja, pero nunca el mismo dia que se inhabilito.
        Assert.Equal(new DateOnly(2026, 10, 20), PlanBloqueos.SeBorraEl(b, true, new DateOnly(2026, 3, 1), false, porBaja: true));
        Assert.Equal(new DateOnly(2026, 12, 29), PlanBloqueos.SeBorraEl(b, true, new DateOnly(2026, 9, 30), false, porBaja: true));
        // Baja sin fecha: desde que se inhabilito.
        Assert.Equal(new DateOnly(2027, 1, 17), PlanBloqueos.SeBorraEl(b, true, null, false, porBaja: true));
        // Bloqueo por baja desactivado, sancionado activo, o protegido: no se borra.
        Assert.Null(PlanBloqueos.SeBorraEl(b, true, new DateOnly(2026, 3, 1), false, porBaja: false));
        Assert.Null(PlanBloqueos.SeBorraEl(b, false, null, false, porBaja: true));
        Assert.Null(PlanBloqueos.SeBorraEl(new(6666, b.BloqueadoEn), false, null, true, true));
    }

    [Fact]
    public void Bloqueo_de_persona_vigente_por_fechas()
    {
        var b = new EmpleadoBloqueo { Motivo = "Sancion", Desde = new(2026, 10, 20), Hasta = new(2026, 10, 22) };
        Assert.False(b.Vigente(new(2026, 10, 19)));
        Assert.True(b.Pendiente(new(2026, 10, 19)));
        Assert.True(b.Vigente(new(2026, 10, 20)));
        Assert.True(b.Vigente(new(2026, 10, 22)));
        Assert.False(b.Vigente(new(2026, 10, 23)));
        Assert.False(b.Pendiente(new(2026, 10, 23)));
        b.Hasta = null;
        Assert.True(b.Vigente(new(2027, 1, 1)));
        b.LevantadoEn = DateTime.Now;
        Assert.False(b.Vigente(new(2027, 1, 1)));
    }
}
