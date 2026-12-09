using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class CalculadorHorasTests
{
    // Conceptos como en Cronos: 1 normales, 3 extras 50, 4 extras 100, 5 extras feriado.
    const int Nor = 1, Ex50 = 3, Ex100 = 4, Fer = 5;
    static readonly ReglasHoras Reglas = new(Nor, Fer, ExtrasMinimoMinutos: 30, SabadoInglesConcepto: Ex100, SabadoInglesDesde: 13 * 60);
    static readonly Dictionary<int, Redondeo> Ul30Tol5 = new() { [Nor] = new(30, 5), [Ex50] = new(30, 5), [Ex100] = new(30, 5), [Fer] = new(30, 5) };

    static long id;
    static DiaFichado Dia(params string[] horas)
    {
        var marcas = horas.Select(h => new Marca(DateTime.Parse(h, System.Globalization.CultureInfo.InvariantCulture), "RELOJ", ++id));
        return Assert.Single(ArmadorJornadas.Armar(marcas));
    }

    // FLX.MD (Flexible Medias): L-V 8 h normales y hasta 12 h al 50; sabado 4 normales + 4 + 4 al 50; domingo 12 h al 100.
    static readonly Horario Flx = new() { Codigo = "FLX.MD", Descripcion = "FLEXIBLE MEDIAS", Tipo = TipoHorario.Flexible, Calculo = "P" };
    static readonly Jornada FlxSemana = new() { DiasSemana = "1111100", Concepto1Id = Nor, Cantidad1 = 480, Concepto2Id = Ex50, Cantidad2 = 720 };
    static readonly Jornada FlxSabado = new() { DiasSemana = "0000010", Concepto1Id = Nor, Cantidad1 = 240, Concepto2Id = Ex50, Cantidad2 = 240, Concepto3Id = Ex50, Cantidad3 = 240, Optativa = true };
    static readonly Jornada FlxDomingo = new() { DiasSemana = "0000001", Concepto1Id = Ex100, Cantidad1 = 720 };

    [Theory]
    [InlineData(25, 30)]  // le faltan 5 para la media hora: redondea para arriba
    [InlineData(24, 0)]   // le faltan 6: para abajo
    [InlineData(58, 60)]
    [InlineData(89, 90)]
    [InlineData(84, 60)]
    [InlineData(480, 480)]
    public void Redondeo_cada_30_minutos_con_tolerancia_de_5(int minutos, int esperado) =>
        Assert.Equal(esperado, CalculadorHoras.Redondear(minutos, new Redondeo(30, 5)));

    [Fact]
    public void Turno_noche_que_sale_un_feriado_paga_esas_horas_como_feriado()
    {
        // González (Lavadero), 09/07 21:48 a 10/07 06:00, y el 10/07 es feriado: las 6 horas despues de las 00:00 son feriado.
        var h = CalculadorHoras.Calcular(Dia("2026-07-09 21:48", "2026-07-10 06:00"), Flx, FlxSemana, Reglas, Ul30Tol5,
            esFeriado: f => f == new DateOnly(2026, 7, 10));
        Assert.Equal(360, h.Minutos(Fer));
        Assert.Equal(480, h.Minutos(Nor)); // el turno sigue con sus 8 horas normales: el feriado se paga aparte
        var sin = CalculadorHoras.Calcular(Dia("2026-07-09 21:48", "2026-07-10 06:00"), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(0, sin.Minutos(Fer));
    }

    [Fact]
    public void Flexible_dia_de_semana_8_normales_y_el_resto_al_50()
    {
        // 07:00 a 12:00 y 13:00 a 17:40: 9:40 trabajadas = 8:00 normales + 1:40 al 50 (redondea a 1:30).
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 07:00", "2026-09-14 12:00", "2026-09-14 13:00", "2026-09-14 17:40"), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(90, h.Minutos(Ex50));
    }

    [Fact]
    public void Flexible_sin_control_de_salidas_no_descuenta_el_almuerzo()
    {
        // 07:00 a 12:00 y 13:00 a 16:20: con control son 8:20 (8 normales y nada al 50, por debajo del minimo);
        // sin control cuenta de 07:00 a 16:20 = 9:20 (8 normales + 1:20 al 50, que redondea a 1:00).
        var dia = Dia("2026-09-14 07:00", "2026-09-14 12:00", "2026-09-14 13:00", "2026-09-14 16:20");
        var con = CalculadorHoras.Calcular(dia, Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(0, con.Minutos(Ex50));
        var sin = CalculadorHoras.Calcular(dia, new Horario { Codigo = "X", Descripcion = "X", Tipo = TipoHorario.Flexible, PausaDescuento = DescuentoPausa.SinControl },
            FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, sin.Minutos(Nor));
        Assert.Equal(60, sin.Minutos(Ex50));
    }

    [Fact]
    public void Extras_por_debajo_del_minimo_no_se_pagan()
    {
        // 8:20 trabajadas: 20 minutos de extras, por debajo del minimo de 30.
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 07:00", "2026-09-14 15:20"), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex50));
    }

    [Fact]
    public void Sabado_despues_de_las_13_las_extras_son_al_100()
    {
        // Sabado 06:00 a 15:00 (9 h): 4 normales (06-10), 3 al 50 (10-13) y 2 al 100 por sabado ingles (13-15).
        var h = CalculadorHoras.Calcular(Dia("2026-09-12 06:00", "2026-09-12 15:00"), Flx, FlxSabado, Reglas, Ul30Tol5);
        Assert.Equal(240, h.Minutos(Nor));
        Assert.Equal(180, h.Minutos(Ex50));
        Assert.Equal(120, h.Minutos(Ex100));
    }

    // Sucursal (planilla de RRHH de Cordoba, agosto 2026): el sabado son 4 h normales antes de las 13; la tarde, al 100; lo que falta
    // a la manana se compensa con la tarde a mitad de valor.
    static readonly Horario Sucursal = new() { Codigo = "S", Descripcion = "SUCURSAL 8 HS", Tipo = TipoHorario.Flexible, Calculo = "P", ModoSabado = ModoSabado.CompensaConLaTarde };
    static readonly Jornada SucursalSabado = new() { DiasSemana = "0000010", Concepto1Id = Nor, Cantidad1 = 240, Concepto2Id = Ex50, Cantidad2 = 720 };
    static readonly Dictionary<int, Redondeo> Ul15 = new() { [Nor] = new(15, 0), [Ex50] = new(15, 0), [Ex100] = new(15, 0) };

    [Theory]
    [InlineData("09:30", "17:30", 255)] // 3:30 a la manana; faltan 0:30 = 0:15 de la tarde; 4:30 - 0:15 = 4,25
    [InlineData("11:00", "19:00", 300)] // 2:00 a la manana; faltan 2:00 = 1:00 de la tarde; 6:00 - 1:00 = 5
    [InlineData("12:30", "20:30", 345)] // 0:30 a la manana; faltan 3:30 = 1:45 de la tarde; 7:30 - 1:45 = 5,75
    public void Sabado_de_sucursal_compensa_la_manana_con_la_tarde(string entra, string sale, int al100)
    {
        var h = CalculadorHoras.Calcular(Dia($"2026-09-12 {entra}", $"2026-09-12 {sale}"), Sucursal, SucursalSabado, Reglas, Ul15);
        Assert.Equal(al100, h.Minutos(Ex100));
        Assert.Equal(240, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex50));
    }

    [Fact]
    public void Sabado_de_sucursal_lo_que_pasa_de_4_antes_de_las_13_es_al_50()
    {
        // 8:00 a 14:00: 4 normales (8-12), 1 al 50 (12-13) y 1 al 100 (13-14).
        var h = CalculadorHoras.Calcular(Dia("2026-09-12 08:00", "2026-09-12 14:00"), Sucursal, SucursalSabado, Reglas, Ul15);
        Assert.Equal(240, h.Minutos(Nor));
        Assert.Equal(60, h.Minutos(Ex50));
        Assert.Equal(60, h.Minutos(Ex100));
    }

    [Fact]
    public void Sabado_de_sucursal_solo_a_la_manana_no_tiene_extras()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-12 09:00", "2026-09-12 13:00"), Sucursal, SucursalSabado, Reglas, Ul15);
        Assert.Equal(240, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex50) + h.Minutos(Ex100));
    }

    [Fact]
    public void Sabado_de_8_a_12_son_4_horas_sin_descanso_incluido()
    {
        // Horario fijo, sabado 8 a 12: trabajar 8 a 12 son 4 normales; 8:30 a 12 son 3:30 (no se completa con descanso).
        var sabado = new Jornada { DiasSemana = "0000010", Entrada1 = 480, Salida1 = 720, VentanaDesde = 360, VentanaHasta = 780, ConceptoAntesId = Ex50, ConceptoDespuesId = Ex50 };
        var sinRedondeo = new Dictionary<int, Redondeo>();
        Assert.Equal(240, CalculadorHoras.Calcular(Dia("2026-10-10 08:00", "2026-10-10 12:00"), Admin, sabado, Reglas, sinRedondeo, sabadoIngles: false).Minutos(Nor));
        Assert.Equal(210, CalculadorHoras.Calcular(Dia("2026-10-10 08:30", "2026-10-10 12:00"), Admin, sabado, Reglas, sinRedondeo, sabadoIngles: false).Minutos(Nor));
    }

    [Fact]
    public void Domingo_todo_al_100()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-13 06:00", "2026-09-13 12:10"), Flx, FlxDomingo, Reglas, Ul30Tol5);
        Assert.Equal(360, h.Minutos(Ex100));
        Assert.False(h.Conceptos.ContainsKey(Nor));
    }

    [Fact]
    public void Feriado_que_paga_como_feriado()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-23 07:00", "2026-09-23 15:00"), Flx, FlxSemana, Reglas, Ul30Tol5, feriadoPagaFeriado: true);
        Assert.Equal(480, h.Minutos(Fer));
        Assert.Single(h.Conceptos);
    }

    // Admin: L-V 07:00 a 15:00; antes de entrar (desde las 06:00) y despues de salir (hasta las 20:00), extras al 50.
    static readonly Horario Admin = new() { Codigo = "Admin", Descripcion = "L A V 7 A 15", Tipo = TipoHorario.Corrido, Calculo = "P" };
    static readonly Jornada AdminSemana = new() { DiasSemana = "1111100", Entrada1 = 420, Salida1 = 900, VentanaDesde = 360, VentanaHasta = 1200, ConceptoAntesId = Ex50, ConceptoDespuesId = Ex50 };

    [Fact]
    public void Corrido_normales_dentro_del_horario_y_extras_fuera()
    {
        // 06:40 a 17:10: 20 min antes (no llega a la media hora) y 2:10 despues (redondea a 2:00).
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 06:40", "2026-09-14 17:10"), Admin, AdminSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(120, h.Minutos(Ex50));
    }

    [Fact]
    public void Corrido_la_hora_extra_de_almuerzo_se_devuelve_al_final_y_no_es_extra()
    {
        // Caso real (Rivaroli, horario Admin 7 a 15 con 30 min de descanso: hay que trabajar 7:30).
        // 07:00 a 12:00 y 13:00 a 15:30: se tomo 1 h de almuerzo y devolvio la media hora al final. 8 normales, sin extras.
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 07:00", "2026-09-14 12:00", "2026-09-14 13:00", "2026-09-14 15:30"), Admin, AdminSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex50));
    }

    [Fact]
    public void Corrido_con_media_hora_de_almuerzo_lo_que_se_queda_despues_es_extra()
    {
        // 07:00 a 12:00 y 12:30 a 16:30: cumplio las 7:30 dentro del horario; la 1:30 despues de las 15 es extra.
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 07:00", "2026-09-14 12:00", "2026-09-14 12:30", "2026-09-14 16:30"), Admin, AdminSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(90, h.Minutos(Ex50));
    }

    [Fact]
    public void Corrido_llega_una_hora_tarde_y_se_queda_dos_compensa_primero()
    {
        // Caso real (Rivaroli 07/09): 08:04 a 11:58 y 13:01 a 17:00. Dentro del horario 5:53; faltan 1:37 para 7:30,
        // que salen de las 2 h despues de las 15. Quedan 23 min de extras: menos que el minimo, no se pagan.
        var h = CalculadorHoras.Calcular(Dia("2026-09-07 08:04", "2026-09-07 11:58", "2026-09-07 13:01", "2026-09-07 17:00"), Admin, AdminSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex50));
    }

    [Fact]
    public void Corrido_fuera_de_la_franja_de_extras_no_se_cuenta()
    {
        // Sale a las 21:00, pero las extras van hasta las 20:00.
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 07:00", "2026-09-14 21:00"), Admin, AdminSemana, Reglas, Ul30Tol5);
        Assert.Equal(300, h.Minutos(Ex50));
        Assert.Equal(60, h.MinutosNoComputados);
    }

    [Fact]
    public void Calculo_parcial_y_total_como_el_ejemplo_del_manual()
    {
        // Manual de Asis XXI: horario 08:00 a 16:00, entra 07:06 y sale 18:22, UL 30 y TOL 10.
        // Parcial: 0:54 -> 1:00 y 2:22 -> 2:30 = 3:30. Total: 3:16 -> 3:00.
        var red = new Dictionary<int, Redondeo> { [Nor] = new(30, 10), [Ex50] = new(30, 10) };
        var jornada = new Jornada { DiasSemana = "1111100", Entrada1 = 480, Salida1 = 960, ConceptoAntesId = Ex50, ConceptoDespuesId = Ex50 };
        var dia = Dia("2026-09-14 07:06", "2026-09-14 18:22");
        Assert.Equal(210, CalculadorHoras.Calcular(dia, new Horario { Codigo = "x", Descripcion = "x", Tipo = TipoHorario.Corrido, Calculo = "P" }, jornada, Reglas, red).Minutos(Ex50));
        Assert.Equal(180, CalculadorHoras.Calcular(dia, new Horario { Codigo = "x", Descripcion = "x", Tipo = TipoHorario.Corrido, Calculo = "T" }, jornada, Reglas, red).Minutos(Ex50));
    }

    [Fact]
    public void Dia_incompleto_no_se_calcula()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 07:00"), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.True(h.Incompleto);
        Assert.Empty(h.Conceptos);
    }

    [Fact]
    public void Sin_jornada_ese_dia_queda_para_que_decida_RRHH()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-13 08:00", "2026-09-13 12:00"), Admin, null, Reglas, Ul30Tol5);
        Assert.Equal(240, h.MinutosSinHorario);
        Assert.Empty(h.Conceptos);
    }

    [Fact]
    public void Sabado_sin_horario_al_50_hasta_las_13_y_al_100_despues_si_se_configura()
    {
        // Caso real (Tomaselli, horario Admin de lunes a viernes): sabado 07:58 a 11:09 -> 3:00 al 50.
        var reglas = Reglas with { ConceptoDiaSinHorario = Ex50 };
        var h = CalculadorHoras.Calcular(Dia("2026-09-05 07:58", "2026-09-05 11:09"), Admin, null, reglas, Ul30Tol5);
        Assert.Equal(180, h.Minutos(Ex50));
        Assert.Equal(0, h.MinutosSinHorario);
        // Un sabado de 09:00 a 15:00: 4 h al 50 y 2 h al 100.
        h = CalculadorHoras.Calcular(Dia("2026-09-05 09:00", "2026-09-05 15:00"), Admin, null, reglas, Ul30Tol5);
        Assert.Equal(240, h.Minutos(Ex50));
        Assert.Equal(120, h.Minutos(Ex100));
        // Domingo: todo al 100.
        h = CalculadorHoras.Calcular(Dia("2026-09-06 08:00", "2026-09-06 12:00"), Admin, null, reglas, Ul30Tol5);
        Assert.Equal(240, h.Minutos(Ex100));
        Assert.Equal(0, h.Minutos(Ex50));
    }

    [Fact]
    public void Turno_noche_cuenta_en_el_dia_en_que_entro()
    {
        // Flexible, lunes 22:00 a martes 07:00: 9 h = 8 normales + 1 al 50, todo del lunes.
        var h = CalculadorHoras.Calcular(Dia("2026-09-14 22:00", "2026-09-15 07:00"), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(60, h.Minutos(Ex50));
    }

    // Nocturnas (plus): 21:00 a 05:00 (decidido por la empresa), horas completas por dia. Casos reales de septiembre.
    [Theory]
    [InlineData("2026-09-21 21:54", "2026-09-22 06:00", 420)] // 7:06 de noche: 7 h
    [InlineData("2026-09-23 20:51", "2026-09-24 07:00", 480)] // toda la franja: 8 h
    [InlineData("2026-09-07 13:56", "2026-09-07 23:02", 120)] // turno tarde que se queda: 2:02 = 2 h
    [InlineData("2026-09-15 03:56", "2026-09-15 15:31", 60)]  // entra antes de las 04: 1:04 = 1 h
    [InlineData("2026-09-15 04:56", "2026-09-15 15:31", 0)]   // 0:04 no llega a una hora
    [InlineData("2026-09-14 05:00", "2026-09-14 14:00", 0)]
    public void Nocturnas_de_21_a_05_en_horas_completas(string entra, string sale, int esperado)
    {
        var h = CalculadorHoras.Calcular(Dia(entra, sale), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(esperado, h.MinutosNocturnos);
    }

    [Fact]
    public void Nocturnas_no_cambian_normales_ni_extras()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-23 20:51", "2026-09-24 07:00"), Flx, FlxSemana, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(120, h.Minutos(Ex50));
        Assert.Equal(480, h.MinutosNocturnos);
    }

    [Fact]
    public void Nocturnas_franja_propia_del_horario_o_ninguna()
    {
        var propia = new Horario { Codigo = "P", Descripcion = "P", Tipo = TipoHorario.Flexible, Nocturnas = ModoNocturnas.Propias, NocturnasDesde = 22 * 60, NocturnasHasta = 5 * 60 };
        var sin = new Horario { Codigo = "N", Descripcion = "N", Tipo = TipoHorario.Flexible, Nocturnas = ModoNocturnas.No };
        Assert.Equal(420, CalculadorHoras.Calcular(Dia("2026-09-21 21:00", "2026-09-22 06:00"), propia, FlxSemana, Reglas, Ul30Tol5).MinutosNocturnos);
        Assert.Equal(0, CalculadorHoras.Calcular(Dia("2026-09-21 21:00", "2026-09-22 06:00"), sin, FlxSemana, Reglas, Ul30Tol5).MinutosNocturnos);
    }

    // Domingo al 100: un horario que tiene el domingo como dia normal (noche del fin de semana).
    static readonly ReglasHoras ReglasDomingo = Reglas with { DomingoAl100 = true };
    static readonly Horario Noche = new() { Codigo = "NOCHE", Descripcion = "NOCHE", Tipo = TipoHorario.Corrido };
    static readonly Jornada NocheDomingo = new() { DiasSemana = "0000001", Entrada1 = 22 * 60, Salida1 = 30 * 60 };
    static readonly Jornada NocheSabado = new() { DiasSemana = "0000010", Entrada1 = 22 * 60, Salida1 = 30 * 60 };

    [Fact]
    public void Domingo_al_100_tambien_las_normales()
    {
        // Domingo 22:00 a lunes 06:00: las 2 h del domingo al 100 y las 6 del lunes normales.
        var h = CalculadorHoras.Calcular(Dia("2026-09-13 22:00", "2026-09-14 06:00"), Noche, NocheDomingo, ReglasDomingo, Ul30Tol5);
        Assert.Equal(360, h.Minutos(Nor));
        Assert.Equal(120, h.Minutos(Ex100));
        // Sabado 22:00 a domingo 06:00: las 6 h del domingo al 100.
        h = CalculadorHoras.Calcular(Dia("2026-09-12 22:00", "2026-09-13 06:00"), Noche, NocheSabado, ReglasDomingo, Ul30Tol5);
        Assert.Equal(120, h.Minutos(Nor));
        Assert.Equal(360, h.Minutos(Ex100));
        // Sin la regla, las normales quedan normales.
        h = CalculadorHoras.Calcular(Dia("2026-09-12 22:00", "2026-09-13 06:00"), Noche, NocheSabado, Reglas, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex100));
    }

    [Fact]
    public void Personal_de_fin_de_semana_no_paga_el_domingo_al_100()
    {
        // Horario de fin de semana: sabado 22:00 a domingo 06:00 es su jornada comun, todo normal.
        var finde = new Horario { Codigo = "FINDE", Descripcion = "FINDE", Tipo = TipoHorario.Corrido, ModoSabado = ModoSabado.FinDeSemana };
        var h = CalculadorHoras.Calcular(Dia("2026-09-12 22:00", "2026-09-13 06:00"), finde, NocheSabado, ReglasDomingo, Ul30Tol5);
        Assert.Equal(480, h.Minutos(Nor));
        Assert.Equal(0, h.Minutos(Ex100));
        // El domingo que termina en un feriado sigue siendo jornada comun (sin horas de feriado aparte).
        h = CalculadorHoras.Calcular(Dia("2026-08-16 22:00", "2026-08-17 06:00"), finde, NocheDomingo, ReglasDomingo, Ul30Tol5,
            esFeriado: f => f == new DateOnly(2026, 8, 17));
        Assert.Equal(0, h.Minutos(Fer));
    }

    [Fact]
    public void Domingo_al_100_aunque_no_se_le_calculen_extras()
    {
        var h = CalculadorHoras.Calcular(Dia("2026-09-12 22:00", "2026-09-13 06:00"), Noche, NocheSabado, ReglasDomingo, Ul30Tol5, calculaExtras: false);
        Assert.Equal(120, h.Minutos(Nor));
        Assert.Equal(360, h.Minutos(Ex100));
    }

    [Fact]
    public void Sabado_despues_de_las_13_todo_al_100_como_Cronos()
    {
        // Caso real (05/09): 11:53 a 18:01 en FLX.MD. Cronos: 1:07 normales y 5:01 al 100.
        var reglas = Reglas with { SabadoInglesTodoAl100 = true };
        var h = CalculadorHoras.Calcular(Dia("2026-09-05 11:53", "2026-09-05 18:01"), Flx, FlxSabado, reglas, Ul30Tol5);
        Assert.Equal(60, h.Minutos(Nor));   // 1:07 redondeado
        Assert.Equal(300, h.Minutos(Ex100)); // 5:01 redondeado
        Assert.Equal(0, h.Minutos(Ex50));
        // Sin la regla: las normales del sabado quedan normales.
        h = CalculadorHoras.Calcular(Dia("2026-09-05 11:53", "2026-09-05 18:01"), Flx, FlxSabado, Reglas, Ul30Tol5);
        Assert.Equal(240, h.Minutos(Nor));
        // A la mañana no cambia nada.
        h = CalculadorHoras.Calcular(Dia("2026-09-12 05:50", "2026-09-12 12:03"), Flx, FlxSabado, reglas, Ul30Tol5);
        Assert.Equal(240, h.Minutos(Nor));
        Assert.Equal(120, h.Minutos(Ex50));
    }

    [Fact]
    public void Sabado_despues_de_las_13_no_se_pierde_aunque_no_calcule_extras()
    {
        var reglas = Reglas with { SabadoInglesTodoAl100 = true };
        var h = CalculadorHoras.Calcular(Dia("2026-09-05 11:53", "2026-09-05 18:01"), Flx, FlxSabado, reglas, Ul30Tol5, calculaExtras: false);
        Assert.Equal(60, h.Minutos(Nor));
        Assert.Equal(150, h.Minutos(Ex100)); // las 2:53 de normales de la tarde (redondeadas); las extras de verdad no
    }
}

