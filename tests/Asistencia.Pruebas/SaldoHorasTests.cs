using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class SaldoHorasTests
{
    const int Nor = 1, Ex50 = 3, Ex100 = 4;
    static readonly ReglasSaldo Reglas = new(Ex50, Ex100, ToleranciaMinutos: 5);

    static DiaSaldo Dia(int dia, int teorico, int trabajado, int ex50 = 0, int ex100 = 0)
    {
        var h = new HorasDia();
        if (trabajado > 0) h.Conceptos[Nor] = Math.Min(trabajado, teorico == 0 ? trabajado : teorico);
        if (ex50 > 0) h.Conceptos[Ex50] = ex50;
        if (ex100 > 0) h.Conceptos[Ex100] = ex100;
        return new DiaSaldo { Fecha = new DateOnly(2026, 10, dia), Teorico = teorico, Trabajado = trabajado, Horas = trabajado > 0 ? h : null };
    }

    [Fact]
    public void La_deuda_de_un_dia_corto_se_descuenta_de_las_extras_siguientes()
    {
        // Lunes trabaja 7 h (debe 1); martes hace 2 al 50: se paga 1.
        var dias = new[] { Dia(5, 480, 420), Dia(6, 480, 600, ex50: 120) };
        Assert.Equal(0, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(60, dias[0].Debe);
        Assert.Equal(60, dias[1].Compensado);
        Assert.Equal(60, dias[1].Horas!.Minutos(Ex50));
    }

    [Fact]
    public void Una_hora_al_100_cubre_dos_de_deuda_y_primero_se_usan_las_del_50()
    {
        // Debe 3 h; el sabado hace 1 al 50 y 2 al 100: el 50 cubre 1 y una hora al 100 cubre las otras 2; se paga 1 al 100.
        var dias = new[] { Dia(5, 480, 300), Dia(10, 240, 480, ex50: 60, ex100: 120) };
        Assert.Equal(0, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(180, dias[1].Compensado);
        Assert.Equal(0, dias[1].Horas!.Minutos(Ex50));
        Assert.Equal(60, dias[1].Horas!.Minutos(Ex100));
    }

    [Fact]
    public void La_falta_sin_justificar_suma_su_jornada_y_un_dia_sin_fichadas_con_novedad_no()
    {
        // Sabado 10 falta sin certificado: debe sus 3:30. El 12 tiene novedad (teorico 0): no suma.
        var falta = new DiaSaldo { Fecha = new DateOnly(2026, 10, 10), Teorico = 210, Trabajado = 0, Falta = true };
        var conNovedad = new DiaSaldo { Fecha = new DateOnly(2026, 10, 12), Teorico = 0, Trabajado = 0 };
        Assert.Equal(210, SaldoHoras.Compensar([falta, conNovedad], Reglas));
        Assert.Equal(210, falta.Debe);
        Assert.Equal(0, conNovedad.Debe);
    }

    [Fact]
    public void La_deuda_pasa_al_mes_siguiente()
    {
        // Debe 2 h el 30/10; el 31 no tiene fichadas pero no es falta (por ejemplo, su reloj no envio datos): no suma.
        var octubre = new[] { Dia(30, 480, 360), Dia(31, 480, 0) };
        int deuda = SaldoHoras.Compensar(octubre, Reglas);
        Assert.Equal(120, deuda);
        var noviembre = new DiaSaldo { Fecha = new DateOnly(2026, 11, 2), Teorico = 480, Trabajado = 540, Horas = new HorasDia { Conceptos = { [Nor] = 480, [Ex50] = 60 } } };
        Assert.Equal(60, SaldoHoras.Compensar([noviembre], Reglas, deuda));
        Assert.Equal(0, noviembre.Horas!.Minutos(Ex50));
    }

    [Fact]
    public void Faltantes_menores_a_la_tolerancia_no_son_deuda()
    {
        var dias = new[] { Dia(5, 480, 476), Dia(6, 480, 540, ex50: 60) };
        Assert.Equal(0, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(0, dias[0].Debe);
        Assert.Equal(60, dias[1].Horas!.Minutos(Ex50));
    }

    [Fact]
    public void Teorico_de_un_horario_fijo_descuenta_el_descanso_incluido()
    {
        var h = new Horario { Codigo = "F7", Descripcion = "7 a 15", Tipo = TipoHorario.Corrido };
        Assert.Equal(450, SaldoHoras.Teorico(h, new Jornada { DiasSemana = "1111100", Entrada1 = 420, Salida1 = 900 }, 30, Nor));
        // Sabado de 8 a 12: jornada corta, sin descanso incluido.
        Assert.Equal(240, SaldoHoras.Teorico(h, new Jornada { DiasSemana = "0000010", Entrada1 = 480, Salida1 = 720 }, 30, Nor));
        var flx = new Horario { Codigo = "S", Descripcion = "S", Tipo = TipoHorario.Flexible };
        Assert.Equal(240, SaldoHoras.Teorico(flx, new Jornada { DiasSemana = "0000010", Concepto1Id = Nor, Cantidad1 = 240 }, 30, Nor));
    }

    // Semana de las 44 horas (AVIOS): lunes 19 a viernes 23 de octubre de 2026 y el sabado 24 compensable de 4 horas.
    static DiaSaldo Sabado(int trabajado = 0, int ex50 = 0, int teorico = 240) => new()
    {
        Fecha = new DateOnly(2026, 10, 24), Teorico = teorico, Trabajado = trabajado, Compensable = true,
        Horas = trabajado > 0 ? new HorasDia { Conceptos = { [Nor] = Math.Min(trabajado, 240) } } : null,
    };
    static List<DiaSaldo> Semana(params int[] extrasLunAVie) =>
        extrasLunAVie.Select((ex, i) => Dia(19 + i, 480, 480 + ex, ex50: ex)).ToList();

    [Fact]
    public void El_sabado_que_no_viene_se_descuenta_de_las_extras_de_la_semana()
    {
        // Lunes a jueves de 6 a 15 (1 extra por dia), viernes de 6 a 14: las 4 extras cubren el sabado; no se paga nada.
        var dias = Semana(60, 60, 60, 60, 0); var sab = Sabado(); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        Assert.Equal(0, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(240, sab.CubiertoSemana);
        Assert.Equal(0, sab.Debe);
        Assert.All(dias.Take(4), d => { Assert.Equal(0, d.Horas!.Minutos(Ex50)); Assert.Equal(60, d.ParaCompensable); });
    }

    [Fact]
    public void Lo_que_sobra_de_la_semana_se_paga()
    {
        // Como Michel: una semana con el viernes hasta las 15 (5 extras): se paga 1.
        var dias = Semana(60, 60, 60, 60, 60); dias.Add(Sabado());
        SaldoHoras.CompensarSemana(dias, Reglas);
        SaldoHoras.Compensar(dias, Reglas);
        Assert.Equal(60, dias.Sum(d => d.Horas?.Minutos(Ex50) ?? 0));
        Assert.Equal(60, dias[4].Horas!.Minutos(Ex50)); // se usan primero las de los primeros dias
    }

    [Fact]
    public void Si_no_alcanzan_las_extras_lo_que_falta_es_deuda_y_no_es_falta()
    {
        var dias = Semana(60, 60, 0, 0, 0); var sab = Sabado(); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        Assert.Equal(120, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(120, sab.CubiertoSemana);
        Assert.Equal(120, sab.Debe);
        Assert.False(sab.Falta);
    }

    [Fact]
    public void Por_periodo_el_sabado_que_abre_el_periodo_no_usa_las_extras_ya_liquidadas()
    {
        // Periodo del 28 al 27 que arranca el sabado 24: las extras de lunes a jueves se pagaron en el periodo anterior.
        var sab = Sabado();
        SaldoHoras.CompensarSemana([sab], Reglas);
        Assert.Equal(240, SaldoHoras.Compensar([sab], Reglas));
        // Y el periodo anterior, que termina el viernes, paga sus 4 extras.
        var anterior = Semana(60, 60, 60, 60, 0);
        SaldoHoras.CompensarSemana(anterior, Reglas);
        Assert.Equal(240, anterior.Sum(d => d.Horas?.Minutos(Ex50) ?? 0));
    }

    [Fact]
    public void Si_viene_el_sabado_las_extras_de_la_semana_se_pagan()
    {
        var dias = Semana(60, 60, 60, 60, 0); var sab = Sabado(trabajado: 240); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        SaldoHoras.Compensar(dias, Reglas);
        Assert.Equal(240, dias.Sum(d => d.Horas?.Minutos(Ex50) ?? 0));
        Assert.Equal(0, sab.CubiertoSemana);
    }

    [Fact]
    public void Si_viene_un_rato_se_compensa_lo_que_le_falto()
    {
        var dias = Semana(60, 60, 60, 60, 0); var sab = Sabado(trabajado: 120); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        SaldoHoras.Compensar(dias, Reglas);
        Assert.Equal(120, sab.CubiertoSemana);
        Assert.Equal(120, dias.Sum(d => d.Horas?.Minutos(Ex50) ?? 0));
    }

    [Fact]
    public void Con_vacaciones_o_feriado_el_sabado_no_se_descuenta()
    {
        // Teorico 0 (novedad o feriado): las extras de la semana se pagan, como el 05/09 de Michel.
        var dias = Semana(60, 60, 60, 60, 0); var sab = Sabado(teorico: 0); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        SaldoHoras.Compensar(dias, Reglas);
        Assert.Equal(240, dias.Sum(d => d.Horas?.Minutos(Ex50) ?? 0));
    }

    [Fact]
    public void Con_feriado_el_lunes_una_hora_mas_de_martes_a_viernes_cubre_el_sabado()
    {
        // Lunes 19 feriado (teorico 0, sin fichadas); martes a viernes hasta las 15: 4 extras, sin deuda.
        var dias = new List<DiaSaldo> { new() { Fecha = new DateOnly(2026, 10, 19), Teorico = 0, Trabajado = 0 } };
        dias.AddRange(Enumerable.Range(20, 4).Select(d => Dia(d, 480, 540, ex50: 60)));
        var sab = Sabado(); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        Assert.Equal(0, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(240, sab.CubiertoSemana);
    }

    [Fact]
    public void Con_feriado_y_solo_tres_extras_queda_una_hora_de_deuda()
    {
        var dias = new List<DiaSaldo> { new() { Fecha = new DateOnly(2026, 10, 19), Teorico = 0, Trabajado = 0 } };
        dias.AddRange(Enumerable.Range(20, 3).Select(d => Dia(d, 480, 540, ex50: 60)));
        dias.Add(Dia(23, 480, 480));
        var sab = Sabado(); dias.Add(sab);
        SaldoHoras.CompensarSemana(dias, Reglas);
        Assert.Equal(60, SaldoHoras.Compensar(dias, Reglas));
        Assert.Equal(60, sab.Debe);
    }

    [Fact]
    public void Lo_que_falta_en_el_dia_se_redondea_a_media_hora_como_Cronos()
    {
        // Baretta 27/08: trabajo 7:42, le faltan 18 minutos: descuenta media hora.
        var reglas = Reglas with { UnidadDeudaMinutos = 30 };
        var dias = new[] { Dia(27, 480, 462) };
        Assert.Equal(30, SaldoHoras.Compensar(dias, reglas));
    }

    [Fact]
    public void Semana_de_noche_es_la_que_termina_mayormente_de_madrugada()
    {
        DateTime H(int dia, int hora, int min = 0) => new(2026, 9, dia, hora, min, 0);
        // Moraglio, 14 al 18/09: de 22:00 a 06:34.
        Assert.True(SaldoHoras.SemanaDeNoche([(H(14, 22), H(15, 6, 34)), (H(15, 22), H(16, 6, 35)), (H(16, 22), H(17, 6, 36))]));
        // González (Lavadero), 18 al 21/08: turnos de 12 horas de 17:34 a 06:00.
        Assert.True(SaldoHoras.SemanaDeNoche([(H(18, 17, 34), H(19, 6)), (H(19, 17, 48), H(20, 6, 1)), (H(20, 17, 40), H(21, 6, 1))]));
        // Semana de tarde que termina a las 00:00, y de mañana: no.
        Assert.False(SaldoHoras.SemanaDeNoche([(H(7, 14, 53), H(8, 0, 0)), (H(8, 14, 47), H(9, 0, 1)), (H(10, 13, 50), H(10, 22))]));
        Assert.False(SaldoHoras.SemanaDeNoche([(H(21, 5, 59), H(21, 14)), (H(22, 6, 1), H(22, 14))]));
        Assert.False(SaldoHoras.SemanaDeNoche([]));
        // Con el fin de turno noche de Configuracion a las 00:00, la de tarde (14 a 0:00) tambien cuenta como noche.
        Assert.True(SaldoHoras.SemanaDeNoche([(H(7, 14, 53), H(8, 0, 0)), (H(8, 14, 47), H(9, 0, 1)), (H(10, 13, 50), H(11, 0, 5))], finTurnoNoche: 0));
    }

    [Fact]
    public void Las_extras_al_100_cubren_el_doble()
    {
        var dias = Semana(0, 0, 0, 0, 0); var sab = Sabado(); dias.Add(sab);
        dias[0].Horas!.Conceptos[Ex100] = 120;
        SaldoHoras.CompensarSemana(dias, Reglas);
        Assert.Equal(240, sab.CubiertoSemana);
        Assert.Equal(0, dias[0].Horas!.Minutos(Ex100));
    }
}
