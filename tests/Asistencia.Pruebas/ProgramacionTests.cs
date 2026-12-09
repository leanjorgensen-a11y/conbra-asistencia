using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class ProgramacionTests
{
    private static DateTime T(string s) => DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Reloj_se_descarga_segun_su_intervalo()
    {
        var r = new Reloj { Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, IntervaloMinutos = 60 };
        Assert.True(r.TocaDescargar(T("2026-10-08 10:00")));              // nunca se descargo
        r.UltimaDescargaEn = T("2026-10-08 09:30");
        Assert.False(r.TocaDescargar(T("2026-10-08 10:00")));
        Assert.True(r.TocaDescargar(T("2026-10-08 10:31")));
        r.DescargaDirecta = false;
        Assert.False(r.TocaDescargar(T("2026-10-08 12:00")));
    }

    [Fact]
    public void Pedir_descarga_no_borra_la_ultima_fecha()
    {
        var r = new Reloj { Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, IntervaloMinutos = 120, UltimaDescargaEn = T("2026-11-13 09:46") };
        r.PedirDescarga(T("2026-11-13 11:20"));
        Assert.Equal(T("2026-11-13 09:20"), r.UltimaDescargaEn);      // sigue habiendo fecha: se baja lo nuevo, sin alerta de "nunca"
        Assert.True(r.TocaDescargar(T("2026-11-13 11:20")));
        r.UltimaDescargaEn = T("2026-11-13 08:00");
        r.PedirDescarga(T("2026-11-13 11:20"));
        Assert.Equal(T("2026-11-13 08:00"), r.UltimaDescargaEn);      // ya tocaba: no se toca
    }

    [Fact]
    public void Reloj_respeta_la_franja_horaria_incluso_si_cruza_la_medianoche()
    {
        var r = new Reloj { Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, IntervaloMinutos = 15,
            DescargaDesde = new TimeOnly(5, 0), DescargaHasta = new TimeOnly(23, 0) };
        Assert.False(r.TocaDescargar(T("2026-10-08 03:00")));
        Assert.True(r.TocaDescargar(T("2026-10-08 12:00")));
        r.DescargaDesde = new TimeOnly(22, 0); r.DescargaHasta = new TimeOnly(6, 0);
        Assert.True(r.TocaDescargar(T("2026-10-08 02:00")));
        Assert.False(r.TocaDescargar(T("2026-10-08 12:00")));
    }

    [Fact]
    public void Envio_diario_semanal_y_mensual()
    {
        var diario = new InformeProgramado { Informe = "resumen", Frecuencia = Frecuencia.Diaria, Destinatarios = "a@b.c", Hora = new(7, 0) };
        Assert.Equal(T("2026-10-09 07:00"), diario.ProximoEnvio(T("2026-10-08 07:00")));
        Assert.Equal(T("2026-10-08 07:00"), diario.ProximoEnvio(T("2026-10-08 06:59")));

        var lunes = new InformeProgramado { Informe = "horas", Frecuencia = Frecuencia.Semanal, DiaSemana = 1, Destinatarios = "a@b.c", Hora = new(8, 0) };
        Assert.Equal(T("2026-10-12 08:00"), lunes.ProximoEnvio(T("2026-10-08 10:00"))); // jueves 8 -> lunes 12

        var mensual = new InformeProgramado { Informe = "horas", Frecuencia = Frecuencia.Mensual, DiaMes = 1, Destinatarios = "a@b.c", Hora = new(6, 30) };
        Assert.Equal(T("2026-11-01 06:30"), mensual.ProximoEnvio(T("2026-10-08 10:00")));
    }

    private static readonly TimeOnly[] Horarios = [new(3, 0), new(10, 0)];

    [Fact]
    public void Reloj_se_pone_en_hora_solo_en_los_horarios_y_si_se_desfaso()
    {
        var r = new Reloj { Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, DesfaseSegundos = 45, DesfaseLeidoEn = T("2026-10-16 09:50") };
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 09:59"), Horarios, 30));  // todavia no es la hora
        Assert.True(r.TocaPonerEnHora(T("2026-10-16 10:00"), Horarios, 30));
        Assert.True(r.TocaPonerEnHora(T("2026-10-16 10:29"), Horarios, 30));
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 10:31"), Horarios, 30));  // paso la ventana: no se hace tarde
        r.PuestaEnHoraEn = T("2026-10-16 10:01");
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 10:05"), Horarios, 30));  // una sola vez por horario
        r.DesfaseLeidoEn = T("2026-10-17 02:55");
        Assert.True(r.TocaPonerEnHora(T("2026-10-17 03:00"), Horarios, 30));   // el horario siguiente
    }

    [Fact]
    public void Reloj_que_perdio_la_hora_se_corrige_enseguida()
    {
        // Volvio la luz a las 06:40 y la descarga de las 06:42 midio que atrasa 7 horas: no espera a las 10.
        var r = new Reloj { Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, DesfaseSegundos = -7 * 3600, DesfaseLeidoEn = T("2026-10-16 06:42"),
            PuestaEnHoraEn = T("2026-10-16 03:00") };
        Assert.True(r.TocaPonerEnHora(T("2026-10-16 06:42"), Horarios, 30));
        r.PuestaEnHoraEn = T("2026-10-16 06:43");                               // fallo: no insiste hasta la proxima medicion
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 06:45"), Horarios, 30));
        r.DesfaseLeidoEn = T("2026-10-16 06:50");
        Assert.True(r.TocaPonerEnHora(T("2026-10-16 06:50"), Horarios, 30));
        r.DesfaseSegundos = 120;                                               // 2 minutos: deriva, espera al horario
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 06:50"), Horarios, 30));
    }

    [Fact]
    public void Motivo_y_anotacion_de_la_puesta_en_hora()
    {
        var r = new Reloj { Id = 7, Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, DesfaseSegundos = -7 * 3600, DesfaseLeidoEn = T("2026-11-18 06:42") };
        Assert.Equal(MotivoAjuste.Desfase, r.MotivoPuestaEnHora());
        r.PuestaEnHoraPedida = true;
        Assert.Equal(MotivoAjuste.Pedido, r.MotivoPuestaEnHora());
        r.PuestaEnHoraMotivo = MotivoAjuste.Caida;
        Assert.Equal(MotivoAjuste.Caida, r.MotivoPuestaEnHora());
        var a = r.AnotarPuestaEnHora(MotivoAjuste.Caida, true, null, 1, "Puesto en hora", T("2026-11-18 06:43"));
        Assert.Equal(-7 * 3600, a.DesfaseSegundos); // no vino del lector: queda el que se midio en la descarga
        Assert.Equal(7, a.RelojId);
        Assert.False(r.PuestaEnHoraPedida);
        Assert.Null(r.PuestaEnHoraMotivo);
        Assert.Equal(1, r.DesfaseSegundos);
        r.DesfaseSegundos = 45;
        Assert.Equal(MotivoAjuste.Horario, r.MotivoPuestaEnHora());
    }

    [Fact]
    public void Pila_gastada_desde_dos_dias_con_la_hora_perdida_en_30_dias()
    {
        var ahora = T("2026-11-18 10:00");
        RelojAjuste A(string en, int desfase) => new() { En = T(en), DesfaseSegundos = desfase, Ok = true };
        var ajustes = new List<RelojAjuste> { A("2026-11-18 06:42", -7 * 3600), A("2026-11-18 06:50", -400), A("2026-11-18 03:00", 40) };
        Assert.False(PilaReloj.HayQueCambiarla(ajustes, ahora));       // dos veces el mismo dia cuenta una
        ajustes.Add(A("2026-10-10 07:00", -3600));
        Assert.False(PilaReloj.HayQueCambiarla(ajustes, ahora));       // hace mas de 30 dias
        ajustes.Add(A("2026-11-12 07:30", 3 * 3600));
        Assert.True(PilaReloj.HayQueCambiarla(ajustes, ahora));
        var p = PilaReloj.Perdidas(ajustes, ahora);
        Assert.Equal(-7 * 3600, p[0].DesfaseSegundos);                  // la mayor del dia, la mas nueva primero
        Assert.StartsWith("18/11 atrasaba", PilaReloj.Detalle(p));
    }

    [Fact]
    public void Reloj_en_hora_o_sin_medicion_reciente_no_se_toca()
    {
        var r = new Reloj { Nombre = "x", Ip = "1.1.1.1", DescargaDirecta = true, DesfaseSegundos = -20, DesfaseLeidoEn = T("2026-10-16 09:50") };
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 10:00"), Horarios, 30));  // 20 s esta dentro del umbral
        r.DesfaseSegundos = -90;
        Assert.True(r.TocaPonerEnHora(T("2026-10-16 10:00"), Horarios, 30));   // atrasa: tambien se corrige
        r.DesfaseLeidoEn = T("2026-10-16 07:00");
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 10:00"), Horarios, 30));  // medicion vieja: no se corrige a ciegas
        r.DescargaDirecta = false;
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 10:00"), Horarios, 30));  // sin descarga directa, nada automatico
        r.PuestaEnHoraPedida = true;
        Assert.True(r.TocaPonerEnHora(T("2026-10-16 15:12"), Horarios, 30));   // pedido desde el panel: a cualquier hora, aunque no se descargue
        r.Activo = false;
        Assert.False(r.TocaPonerEnHora(T("2026-10-16 15:12"), Horarios, 30));  // inactivo, nunca
    }

    [Theory]
    [InlineData(null, "sin dato de hora")]
    [InlineData(0, "en hora")]
    [InlineData(45, "adelanta 45 s")]
    [InlineData(-130, "atrasa 2 min 10 s")]
    [InlineData(120, "adelanta 2 min")]
    public void Texto_del_desfase(int? segundos, string texto) => Assert.Equal(texto, HoraReloj.Texto(segundos));
}
