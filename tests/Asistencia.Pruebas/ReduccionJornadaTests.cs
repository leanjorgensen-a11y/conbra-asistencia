using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

/// <summary>Lactancia: una hora menos cada 8 de jornada (proporcional) y lo trabajado de mas va como extra.</summary>
public class ReduccionJornadaTests
{
    const int Nor = 1, Ex50 = 3, Ex100 = 4, Fer = 5;
    static readonly ReglasHoras Reglas = new(Nor, Fer, ExtrasMinimoMinutos: 30, SabadoInglesConcepto: Ex100, SabadoInglesDesde: 13 * 60);
    static readonly Dictionary<int, Redondeo> Ul30Tol5 = new() { [Nor] = new(30, 5), [Ex50] = new(30, 5), [Ex100] = new(30, 5), [Fer] = new(30, 5) };
    static readonly Horario Flex = new() { Codigo = "F", Descripcion = "FLEXIBLE", Tipo = TipoHorario.Flexible, Calculo = "P" };
    static readonly Jornada Semana = new() { DiasSemana = "1111100", Concepto1Id = Nor, Cantidad1 = 480, Concepto2Id = Ex50, Cantidad2 = 720 };
    static readonly Jornada Sabado = new() { DiasSemana = "0000010", Concepto1Id = Nor, Cantidad1 = 240, Concepto2Id = Ex50, Cantidad2 = 720 };

    static long id;
    static DiaFichado Dia(params string[] horas) =>
        Assert.Single(ArmadorJornadas.Armar(horas.Select(h => new Marca(DateTime.Parse(h, System.Globalization.CultureInfo.InvariantCulture), "RELOJ", ++id))));

    [Theory]
    [InlineData(480, 60)]
    [InlineData(240, 30)]
    [InlineData(420, 53)] // 7 h: 52,5 redondea a 53
    [InlineData(0, 0)]
    public void Reduce_en_proporcion_a_la_jornada(int teorico, int esperado) => Assert.Equal(esperado, ReduccionJornada.Minutos(teorico, 60));

    [Fact]
    public void Jornada_de_8_pide_7_y_no_toca_la_del_horario()
    {
        var j = ReduccionJornada.Aplicar(Semana, Flex, 60, 30, Nor)!;
        Assert.Equal(420, j.Cantidad1);
        Assert.Equal(480, Semana.Cantidad1); // la original, compartida por todos los que tienen ese horario, queda igual
        Assert.Equal(210, ReduccionJornada.Aplicar(Sabado, Flex, 60, 30, Nor)!.Cantidad1); // 4 h: se compensa media hora
    }

    [Fact]
    public void Si_trabaja_las_8_horas_la_hora_de_lactancia_va_como_extra()
    {
        var j = ReduccionJornada.Aplicar(Semana, Flex, 60, 30, Nor);
        var ocho = CalculadorHoras.Calcular(Dia("2026-11-09 08:00", "2026-11-09 16:00"), Flex, j, Reglas, Ul30Tol5);
        Assert.Equal(420, ocho.Minutos(Nor));
        Assert.Equal(60, ocho.Minutos(Ex50));
        var siete = CalculadorHoras.Calcular(Dia("2026-11-09 08:00", "2026-11-09 15:00"), Flex, j, Reglas, Ul30Tol5);
        Assert.Equal(420, siete.Minutos(Nor)); // cumple su jornada
        Assert.Equal(0, siete.Minutos(Ex50));
    }

    [Fact]
    public void En_un_horario_fijo_sale_antes()
    {
        var fijo = new Horario { Codigo = "Admin", Descripcion = "7 a 15", Tipo = TipoHorario.Corrido, Calculo = "P" };
        var j = new Jornada { DiasSemana = "1111100", Entrada1 = 7 * 60, Salida1 = 15 * 60 };
        // 7 a 15 es "de 8 horas" (aunque pida 7:30 por el descanso incluido): con lactancia sale a las 14.
        var r = ReduccionJornada.Aplicar(j, fijo, 60, 30, Nor)!;
        Assert.Equal(7 * 60, r.Entrada1);
        Assert.Equal(14 * 60, r.Salida1);
        Assert.Equal(15 * 60, j.Salida1);
    }
}
