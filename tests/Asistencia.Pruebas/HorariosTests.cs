using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

public class HorariosTests
{
    [Theory]
    [InlineData("7", 420)]
    [InlineData("7:30", 450)]
    [InlineData("07.30", 450)]
    [InlineData("730", 450)]
    [InlineData("0730", 450)]
    [InlineData("22:00", 1320)]
    [InlineData("24:00", 0)]
    [InlineData(" 8 hs ", 480)]
    public void Lee_horas_escritas_a_mano(string texto, int minutos)
    {
        Assert.True(HorasTexto.TryHora(texto, out var m));
        Assert.Equal(minutos, m);
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("7:75")]
    [InlineData("siete")]
    public void Rechaza_horas_invalidas(string texto) => Assert.False(HorasTexto.TryHora(texto, out _));

    [Fact]
    public void Vacio_es_sin_valor()
    {
        Assert.True(HorasTexto.TryHora("  ", out var m));
        Assert.Null(m);
    }

    [Fact]
    public void Turno_noche_la_salida_es_del_dia_siguiente()
    {
        // Como lo guarda Cronos: horario NocheFinde de 18:00 a 02:00, extras de 13:00 a 09:00 del dia siguiente.
        int entra = 1080;
        int? sale = HorasTexto.Despues(120, entra);
        Assert.Equal(1560, sale);
        Assert.Equal(780, HorasTexto.Antes(780, entra));
        Assert.Equal(1980, HorasTexto.Despues(540, sale));
        // Extras desde las 20:00 del dia anterior para un turno que empieza a las 00:00.
        Assert.Equal(-240, HorasTexto.Antes(1200, 0));
    }

    [Fact]
    public void Las_horas_guardadas_vuelven_igual_al_editarlas()
    {
        // Horario ROTATIVO de Cronos, turno noche: entra 22:00, sale 06:00, extras hasta las 10:00 del dia siguiente.
        foreach (var (guardada, referencia) in new[] { (1800, 1320), (2040, 1800), (1440, 840) })
        {
            Assert.True(HorasTexto.TryHora(HorasTexto.Mostrar(guardada), out var leida));
            Assert.Equal(guardada, HorasTexto.Despues(leida, referencia));
        }
    }

    [Theory]
    [InlineData("8", 480)]
    [InlineData("8:30", 510)]
    [InlineData("12:00", 720)]
    public void Lee_duraciones(string texto, int minutos)
    {
        Assert.True(HorasTexto.TryDuracion(texto, out var m));
        Assert.Equal(minutos, m);
    }

    private static Horario Rotativo6x2() => new()
    {
        Codigo = "6x2", Descripcion = "6 x 2", Tipo = TipoHorario.Corrido, Rotativo = true,
        Jornadas =
        [
            new Jornada { Orden = 1, DiasSemana = "0000000", DiasCiclo = 6, Entrada1 = 360, Salida1 = 840 },
            new Jornada { Orden = 2, DiasSemana = "0000000", DiasCiclo = 2 },
        ],
    };

    [Fact]
    public void Rotativo_sigue_el_ciclo_desde_el_inicio()
    {
        var h = Rotativo6x2();
        var inicio = new DateOnly(2026, 10, 1);
        Assert.Equal(1, h.JornadaDelDia(inicio, inicio)?.Orden);
        Assert.Equal(1, h.JornadaDelDia(inicio.AddDays(5), inicio)?.Orden);
        Assert.Equal(2, h.JornadaDelDia(inicio.AddDays(6), inicio)?.Orden);
        Assert.Equal(2, h.JornadaDelDia(inicio.AddDays(7), inicio)?.Orden);
        Assert.Equal(1, h.JornadaDelDia(inicio.AddDays(8), inicio)?.Orden); // vuelve a empezar
        Assert.Equal(2, h.JornadaDelDia(inicio.AddDays(-1), inicio)?.Orden); // tambien hacia atras
    }

    [Fact]
    public void Rotativo_sin_inicio_no_tiene_jornada()
    {
        Assert.Null(Rotativo6x2().JornadaDelDia(new DateOnly(2026, 10, 1), null));
    }

    [Fact]
    public void Horario_semanal_usa_el_dia_de_la_semana()
    {
        var h = new Horario
        {
            Codigo = "Adm", Descripcion = "Adm", Tipo = TipoHorario.Corrido,
            Jornadas =
            [
                new Jornada { Orden = 1, DiasSemana = "1111100", Entrada1 = 420, Salida1 = 900 },
                new Jornada { Orden = 2, DiasSemana = "0000010", Entrada1 = 420, Salida1 = 660 },
            ],
        };
        Assert.Equal(1, h.JornadaDelDia(new DateOnly(2026, 10, 9), null)?.Orden); // viernes
        Assert.Equal(2, h.JornadaDelDia(new DateOnly(2026, 10, 10), null)?.Orden); // sabado
        Assert.Null(h.JornadaDelDia(new DateOnly(2026, 10, 11), null)); // domingo: franco
    }
}
