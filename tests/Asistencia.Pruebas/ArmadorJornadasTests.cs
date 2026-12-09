using Asistencia.Datos.Calculo;

namespace Asistencia.Pruebas;

public class ArmadorJornadasTests
{
    private static long id;
    private static Marca M(string fechaHora) =>
        new(DateTime.Parse(fechaHora, System.Globalization.CultureInfo.InvariantCulture), "RELOJ", ++id);

    private static string Texto(DiaFichado d) =>
        string.Join(" ", d.Tramos.Select(t => $"{t.Entrada?.FechaHora:HH:mm}-{t.Salida?.FechaHora:HH:mm}"));

    [Fact]
    public void Dia_en_curso_la_ultima_entrada_queda_abierta()
    {
        // Caso real (14/10/2026): entra 08:04, sale a almorzar 12:38, vuelve 13:39 y sigue trabajando.
        var marcas = new[] { M("2026-10-14 08:04"), M("2026-10-14 12:38"), M("2026-10-14 13:39") };
        var hoy = Assert.Single(ArmadorJornadas.Armar(marcas, ahora: new DateTime(2026, 10, 14, 15, 0, 0)));
        Assert.Equal("08:04-12:38 13:39-", Texto(hoy));
        Assert.Equal(274, hoy.MinutosTrabajados);

        // Ya cerrado el dia (sin "ahora"), se arma como siempre: ante la duda, el menor tiempo trabajado.
        var cerrado = Assert.Single(ArmadorJornadas.Armar(marcas));
        Assert.Equal("08:04- 12:38-13:39", Texto(cerrado));
    }

    [Fact]
    public void Una_entrada_olvidada_no_corre_toda_la_semana()
    {
        // Caso real (legajo 289, octubre 2026): el martes 20 no ficho la entrada; sale 16:45, y sigue de 07:56 a 17:02...
        var marcas = new[] { M("2026-10-19 07:51"), M("2026-10-19 17:05"), M("2026-10-20 16:45"), M("2026-10-21 07:56"),
            M("2026-10-21 17:02"), M("2026-10-22 07:57"), M("2026-10-22 17:03"), M("2026-10-23 07:27"), M("2026-10-23 16:30") };
        var dias = ArmadorJornadas.Armar(marcas);
        Assert.Equal(["07:51-17:05", "16:45-", "07:56-17:02", "07:57-17:03", "07:27-16:30"], dias.Select(Texto));
        Assert.True(dias[1].Incompleto);
        // Un turno de 12 horas de noche sigue siendo un turno (no se corta).
        var noche = ArmadorJornadas.Armar([M("2026-08-18 17:34"), M("2026-08-19 06:00"), M("2026-08-19 17:48"), M("2026-08-20 06:01")]);
        Assert.Equal(["17:34-06:00", "17:48-06:01"], noche.Select(Texto));
    }

    [Fact]
    public void Si_ficho_dos_veces_y_le_falta_la_otra_fichada_queda_incompleto()
    {
        // Caso real (Cabrera, 10/08/2026): sin la entrada, fichó la salida a las 15:05 y otra vez a las 15:10.
        var d = Assert.Single(ArmadorJornadas.Armar([M("2026-08-10 15:05"), M("2026-08-10 15:10")]));
        Assert.True(d.Incompleto);
        var normal = Assert.Single(ArmadorJornadas.Armar([M("2026-08-11 05:54"), M("2026-08-11 15:06")]));
        Assert.False(normal.Incompleto);
    }

    [Fact]
    public void Dia_con_salida_y_regreso_al_mediodia()
    {
        var dias = ArmadorJornadas.Armar(
            [M("2026-10-05 07:58"), M("2026-10-05 12:01"), M("2026-10-05 12:59"), M("2026-10-05 17:03")]);

        var d = Assert.Single(dias);
        Assert.Equal(new DateOnly(2026, 10, 5), d.Fecha);
        Assert.Equal("07:58-12:01 12:59-17:03", Texto(d));
        Assert.False(d.Incompleto);
        Assert.Equal(243 + 244, d.MinutosTrabajados);
        Assert.Equal(58, Assert.Single(d.Intervalos).Minutos);
    }

    [Fact]
    public void Consulta_familiar_con_tope_de_4_horas_cubre_solo_hasta_ahi()
    {
        // Trabaja una hora, sale a las 08:00 y vuelve a las 13:00: el motivo cubre de 08:00 a 12:00 (4 h) y queda 1 h sin cubrir.
        var marcas = new[] { M("2026-10-06 07:00"), M("2026-10-06 08:00"), M("2026-10-06 13:00"), M("2026-10-06 16:00") };
        var consulta = new IntervaloJustificado(8, DateTime.Parse("2026-10-06 08:00"), DateTime.Parse("2026-10-06 12:00"), 20);
        var salida = Assert.Single(Assert.Single(ArmadorJornadas.Armar(marcas, [consulta])).Intervalos);
        Assert.True(salida.Justificado);
        Assert.Equal(new DateTime(2026, 10, 6, 12, 0, 0), salida.CubiertaHasta);
        Assert.Equal(60, salida.MinutosSinCubrir);

        // Si vuelve a las 10:00, la consulta la cubre entera.
        var corta = new[] { M("2026-10-07 07:00"), M("2026-10-07 08:00"), M("2026-10-07 10:00"), M("2026-10-07 16:00") };
        var consulta2 = new IntervaloJustificado(9, DateTime.Parse("2026-10-07 08:00"), DateTime.Parse("2026-10-07 10:00"), 20);
        Assert.Equal(0, Assert.Single(Assert.Single(ArmadorJornadas.Armar(corta, [consulta2])).Intervalos).MinutosSinCubrir);
    }

    [Fact]
    public void Se_retira_antes_por_una_consulta_y_no_vuelve()
    {
        // Entra 07:00, se va a las 08:00 y no vuelve: la consulta de 08:00 a 12:00 queda pegada a la salida (no es un intervalo).
        var marcas = new[] { M("2026-10-08 07:00"), M("2026-10-08 08:00") };
        var consulta = new IntervaloJustificado(10, DateTime.Parse("2026-10-08 08:00"), DateTime.Parse("2026-10-08 12:00"), 20);
        var otroDia = new IntervaloJustificado(11, DateTime.Parse("2026-10-09 08:00"), DateTime.Parse("2026-10-09 10:00"), 20);
        var dia = Assert.Single(ArmadorJornadas.Armar(marcas, [consulta, otroDia]));
        Assert.Empty(dia.Intervalos);
        Assert.Equal(consulta, Assert.Single(dia.Fuera!));
    }

    [Fact]
    public void Salida_al_medico_queda_justificada_por_la_novedad_horaria()
    {
        var medico = new IntervaloJustificado(7, DateTime.Parse("2026-10-05 10:00"), DateTime.Parse("2026-10-05 11:30"), 14);
        var dias = ArmadorJornadas.Armar(
            [M("2026-10-05 08:00"), M("2026-10-05 10:02"), M("2026-10-05 11:25"), M("2026-10-05 16:00")], [medico]);

        var fuera = Assert.Single(Assert.Single(dias).Intervalos);
        Assert.True(fuera.Justificado);
        Assert.Equal(7, Assert.Single(fuera.Novedades).Id);
    }

    [Fact]
    public void Fichadas_repetidas_dentro_de_5_minutos_se_descartan()
    {
        var a = M("2026-10-05 08:00"); var b = M("2026-10-05 08:00:40"); var c = M("2026-10-05 08:04"); var e = M("2026-10-05 16:00");
        var d = Assert.Single(ArmadorJornadas.Armar([a, b, c, e]));
        Assert.Equal([a, e], d.Marcas);
        Assert.Equal([b, c], d.Duplicadas);
        Assert.Equal(480, d.MinutosTrabajados);
    }

    [Fact]
    public void Turno_tarde_que_termina_despues_de_medianoche()
    {
        // Caso real (legajo 02981, semana del 5/10/2026): turno de 14 a 01.
        var dias = ArmadorJornadas.Armar([
            M("2026-10-05 13:52"), M("2026-10-06 01:08"),
            M("2026-10-06 13:55"), M("2026-10-07 01:12"),
            M("2026-10-07 13:54"), M("2026-10-07 22:07"),
            M("2026-10-08 13:57")]);

        Assert.Equal(["05/10 13:52-01:08", "06/10 13:55-01:12", "07/10 13:54-22:07", "08/10 13:57-"],
            dias.Select(d => $"{d.Fecha:dd/MM} {Texto(d)}"));
        Assert.Equal(676, dias[0].MinutosTrabajados);
        Assert.Empty(dias[2].Intervalos);
    }

    [Fact]
    public void Turno_noche_de_22_a_06()
    {
        // Caso real (legajo 02981, semana del 21/09/2026): antes se leia como "06:09 a 21:53" (15 h).
        var dias = ArmadorJornadas.Armar([
            M("2026-09-21 21:53"), M("2026-09-22 06:09"),
            M("2026-09-22 21:53"), M("2026-09-23 06:02"),
            M("2026-09-23 21:50"), M("2026-09-24 06:03")]);

        Assert.Equal(["21/09 21:53-06:09", "22/09 21:53-06:02", "23/09 21:50-06:03"],
            dias.Select(d => $"{d.Fecha:dd/MM} {Texto(d)}"));
        Assert.All(dias, d => Assert.False(d.Incompleto));
    }

    [Fact]
    public void Si_la_lista_empieza_con_una_salida_no_se_corren_los_pares()
    {
        // La primera fichada es la salida de un turno que empezo antes del rango leido.
        var dias = ArmadorJornadas.Armar([
            M("2026-10-06 01:08"),
            M("2026-10-06 13:55"), M("2026-10-07 01:12"),
            M("2026-10-07 13:54"), M("2026-10-07 22:07")]);

        // La fichada suelta queda marcada para revisar; lo importante es que los turnos siguientes queden bien.
        Assert.Equal(["06/10 01:08- 13:55-01:12", "07/10 13:54-22:07"], dias.Select(d => $"{d.Fecha:dd/MM} {Texto(d)}"));
        Assert.True(dias[0].Incompleto);
        Assert.False(dias[1].Incompleto);
    }

    [Fact]
    public void Una_salida_olvidada_no_arrastra_a_los_dias_siguientes()
    {
        // El martes falta la salida: el resto de la semana tiene que quedar bien emparejado.
        var dias = ArmadorJornadas.Armar([
            M("2026-10-05 08:00"), M("2026-10-05 16:00"),
            M("2026-10-06 08:02"),
            M("2026-10-07 07:58"), M("2026-10-07 16:01"),
            M("2026-10-08 08:00"), M("2026-10-08 16:00")]);

        Assert.Equal(["05/10 08:00-16:00", "06/10 08:02-", "07/10 07:58-16:01", "08/10 08:00-16:00"],
            dias.Select(d => $"{d.Fecha:dd/MM} {Texto(d)}"));
        Assert.True(dias[1].Incompleto);
        Assert.False(dias[2].Incompleto);
    }

    [Fact]
    public void Un_turno_mas_largo_que_el_maximo_no_se_empareja()
    {
        var dias = ArmadorJornadas.Armar([M("2026-10-05 06:00"), M("2026-10-05 23:30")], reglas: new ReglasArmado(MaxMinutosTurno: 16 * 60));
        Assert.All(dias, d => Assert.True(d.Incompleto));
    }

    [Fact]
    public void Un_turno_de_17_horas_se_empareja()
    {
        // Lencina 25/09/2026: entro 05:54 y salio 23:00 (cargada a mano), con los dias de al lado normales.
        var dias = ArmadorJornadas.Armar([M("2026-09-24 05:53"), M("2026-09-24 12:11"), M("2026-09-24 13:54"), M("2026-09-24 18:08"),
            M("2026-09-25 05:54"), M("2026-09-25 23:00"), M("2026-09-26 05:53"), M("2026-09-26 10:39")]);
        Assert.Equal(["24/09 05:53-12:11 13:54-18:08", "25/09 05:54-23:00", "26/09 05:53-10:39"], dias.Select(d => $"{d.Fecha:dd/MM} {Texto(d)}"));
        Assert.Equal(17 * 60 + 6, dias[1].MinutosTrabajados);
    }

    [Fact]
    public void Una_salida_sin_entrada_no_se_empareja_con_la_entrada_del_dia_siguiente()
    {
        // 16 h entre la salida de un dia y la entrada del otro: si falto la entrada, la fichada queda suelta (no se arma 14:01-06:03).
        var dias = ArmadorJornadas.Armar([M("2026-06-01 14:01"), M("2026-06-02 06:03"), M("2026-06-02 14:16")]);
        Assert.Equal(["01/06 14:01-", "02/06 06:03-14:16"], dias.Select(d => $"{d.Fecha:dd/MM} {Texto(d)}"));
    }

    [Fact]
    public void El_tramo_minimo_sale_de_la_configuracion()
    {
        var marcas = new[] { M("2026-10-05 15:05"), M("2026-10-05 15:25") };
        Assert.True(ArmadorJornadas.Armar(marcas)[0].Incompleto); // 20 min: menos que los 30 de fabrica
        Assert.False(ArmadorJornadas.Armar(marcas, reglas: new ReglasArmado(TramoMinimoMinutos: 15))[0].Incompleto);
    }

    [Fact]
    public void Salida_al_laboratorio_justificada_cuenta_como_trabajada()
    {
        // Caso real (Rios Dalma, 17/09/2026): 06:00 a 15:00 con salida al laboratorio de 07:31 a 08:18 justificada.
        const int lab = 22, tramite = 19;
        var marcas = new[] { M("2026-09-17 06:00"), M("2026-09-17 07:31"), M("2026-09-17 08:18"), M("2026-09-17 15:00") };
        var salida = new IntervaloJustificado(30, DateTime.Parse("2026-09-17 07:31"), DateTime.Parse("2026-09-17 08:18"), lab);
        var dia = Assert.Single(ArmadorJornadas.Armar(marcas, [salida]));
        Assert.Equal(493, dia.MinutosTrabajados);

        var trabajada = dia.ConSalidasTrabajadas(new HashSet<int> { lab });
        Assert.Equal("06:00-15:00", Texto(trabajada));
        Assert.Equal(540, trabajada.MinutosTrabajados);
        Assert.Empty(trabajada.Intervalos);

        // Otro motivo (tramite personal) se sigue descontando.
        Assert.Equal(493, dia.ConSalidasTrabajadas(new HashSet<int> { tramite }).MinutosTrabajados);

        // Cubierta en parte (07:31 a 08:00): se descuenta entera.
        var parcial = new IntervaloJustificado(31, DateTime.Parse("2026-09-17 07:31"), DateTime.Parse("2026-09-17 08:00"), lab);
        var diaParcial = Assert.Single(ArmadorJornadas.Armar(marcas, [parcial]));
        Assert.Equal(493, diaParcial.ConSalidasTrabajadas(new HashSet<int> { lab }).MinutosTrabajados);

        // Sin justificar: igual.
        var sinNovedad = Assert.Single(ArmadorJornadas.Armar(marcas));
        Assert.Equal(493, sinNovedad.ConSalidasTrabajadas(new HashSet<int> { lab }).MinutosTrabajados);
    }
}
