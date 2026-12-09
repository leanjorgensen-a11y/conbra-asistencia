using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>Un dia con su estado, las horas calculadas para liquidar (ya descontadas las extras que cubren deuda) y su saldo.</summary>
public sealed record DiaLiquidado(FilaDia Fila, HorasDia? Horas, DiaSaldo? Saldo = null);

/// <summary>
/// Horas a liquidar por persona y dia: arma los dias (EstadoDia) y les aplica CalculadorHoras con las reglas
/// de Configuracion y el redondeo de cada concepto. Es lo que RRHH hoy suma a mano dia por dia.
/// </summary>
public sealed class LiquidacionHoras(AsistenciaContext db, EstadoDia estado, ConfiguracionSistema configuracion)
{
    public List<Concepto> Conceptos { get; private set; } = [];
    public int ConceptoNormales { get; private set; }

    /// <param name="saldoDesde">
    /// Desde cuando corre el banco de horas (por defecto, el de Configuracion). La planilla de extras lo arranca en el
    /// primer dia del periodo, en cero: da el neto del periodo, como Cronos (el saldo anterior se arrastra aparte).
    /// </param>
    /// <param name="porPeriodo">
    /// Cada periodo (del 28 al 27) queda cerrado, como la planilla de RRHH: las extras del periodo se pagan aunque el sabado
    /// de su semana caiga en el periodo que viene, y el sabado que abre un periodo, si no viene, arranca debiendo.
    /// </param>
    public async Task<List<DiaLiquidado>> CalcularAsync(List<Empleado> empleados, DateOnly desde, DateOnly hasta, DateOnly? saldoDesde = null, bool porPeriodo = false)
    {
        var cfg = await configuracion.ObtenerAsync();
        Conceptos = await db.Conceptos.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
        var porCodigo = Conceptos.ToDictionary(c => c.Codigo, StringComparer.OrdinalIgnoreCase);
        ConceptoNormales = porCodigo.TryGetValue("hNor", out var nor) ? nor.Id : 0;
        var reglas = new ReglasHoras(ConceptoNormales, porCodigo.GetValueOrDefault("hExFer")?.Id,
            cfg.ExtrasMinimoMinutos, cfg.ExtrasMaximoHoras * 60,
            porCodigo.GetValueOrDefault(cfg.SabadoInglesConcepto)?.Id, (int)cfg.SabadoInglesDesde.TotalMinutes,
            cfg.DescansoIncluidoMinutos,
            porCodigo.GetValueOrDefault(cfg.ConceptoDiaSinHorario)?.Id, // NINGUNO no es un concepto: queda para revisar
            (int)cfg.NocturnasDesde.TotalMinutes, (int)cfg.NocturnasHasta.TotalMinutes, cfg.NocturnasUnidadMinutos, cfg.NocturnasToleranciaMinutos,
            cfg.DomingoAl100, cfg.SabadoInglesTodoAl100, cfg.HorasJornadaConDescanso * 60,
            (await db.Justificaciones.AsNoTracking().Where(j => j.SalidaCuentaTrabajada).Select(j => j.Id).ToListAsync()).ToHashSet());
        var redondeos = Conceptos.ToDictionary(c => c.Id, c => new Redondeo(c.UnidadMinutos, c.ToleranciaMinutos));
        // Saldo de horas continuo: la deuda viene de antes del periodo pedido, asi que se calcula desde que corre el saldo.
        SaldoDesde = (saldoDesde ?? cfg.SaldoHorasDesde) is DateOnly sd && sd <= hasta ? sd : null;
        var inicio = SaldoDesde is DateOnly s0 && s0 < desde ? s0 : desde;
        // Semanas completas: el sabado compensable se cubre con las extras de su semana, aunque caigan fuera del periodo.
        inicio = inicio.AddDays(-(((int)inicio.DayOfWeek + 6) % 7));
        var fin = hasta.AddDays((7 - (int)hasta.DayOfWeek) % 7);
        var filas = await estado.ArmarAsync(empleados, inicio, fin);
        var feriados = estado.Feriados; // por persona: sector y feriados compensados
        var dias = filas.Select(f => new DiaLiquidado(f, f.Dia is { MinutosTrabajados: > 0 } || f.Dia?.Incompleto == true
            ? CalculadorHoras.Calcular(f.Dia, f.HorarioDelDia, f.Jornada, reglas, redondeos,
                f.Empleado.CalculaExtras, f.Empleado.SabadoIngles,
                feriados.De(f.Empleado, f.Fecha)?.PagaFeriado == true,
                fecha => feriados.De(f.Empleado, fecha)?.PagaFeriado == true)
            : null)).ToList();

        // Semanas de turno noche de cada persona (la mayoria de los turnos termina al dia siguiente).
        static DateOnly Lunes(DateOnly f) => f.AddDays(-(((int)f.DayOfWeek + 6) % 7));
        var turnoNoche = dias.Where(d => d.Fila.Fecha.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday
                                      && d.Fila.Dia?.Tramos.FirstOrDefault()?.Entrada != null && d.Fila.Dia.Tramos[^1].Salida != null)
            .GroupBy(d => (d.Fila.Empleado.Id, Lunes(d.Fila.Fecha)))
            .Where(g => SaldoHoras.SemanaDeNoche(g.Select(d => (d.Fila.Dia!.Tramos[0].Entrada!.FechaHora, d.Fila.Dia.Tramos[^1].Salida!.FechaHora)), (int)cfg.FinTurnoNoche.TotalMinutes))
            .Select(g => g.Key).ToHashSet();
        // Como Cronos: el sabado se perdona solo si hizo el turno noche que llega al sabado (o el que termina en un viernes
        // feriado). Si no vino al turno que termina en un feriado, ese turno no se debe: es del feriado.
        bool EsFeriado(Empleado e, DateOnly f) => feriados.De(e, f) != null;
        bool VisperaDeNoche(DiaLiquidado d) => d.Fila.Laborable && d.Fila.Dia is not { MinutosTrabajados: > 0 }
                                               && turnoNoche.Contains((d.Fila.Empleado.Id, Lunes(d.Fila.Fecha)))
                                               && EsFeriado(d.Fila.Empleado, d.Fila.Fecha.AddDays(1));
        var llegaAlSabado = dias.Where(d => d.Fila.Dia is { MinutosTrabajados: > 0 } && d.Fila.Dia.Tramos.LastOrDefault()?.Salida is { } sal
                                            && DateOnly.FromDateTime(sal.FechaHora) is var fs
                                            && fs > d.Fila.Fecha && Lunes(fs) == Lunes(d.Fila.Fecha)
                                            && (fs.DayOfWeek == DayOfWeek.Saturday || fs.DayOfWeek == DayOfWeek.Friday && EsFeriado(d.Fila.Empleado, fs)))
            .Select(d => (d.Fila.Empleado.Id, Lunes(d.Fila.Fecha))).ToHashSet();
        var deNoche = turnoNoche.Where(llegaAlSabado.Contains).ToHashSet();
        // Lo que debe (sabados compensables, dias cortos, faltas) se descuenta solo de las extras al 50 %, como en la planilla de
        // RRHH: las del 100 % (sabado a la tarde, domingo) se pagan enteras.
        var reglasSaldo = new ReglasSaldo(porCodigo.GetValueOrDefault("hEx50")?.Id, null, cfg.ToleranciaFaltanteMinutos,
            UnidadDeudaMinutos: cfg.UnidadDeudaMinutos); // como Cronos (hDsto): lo que falta en el dia se descuenta por medias horas
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        // Lo justificado (salidas, llegadas tarde, retiros; los motivos con tope, hasta el tope) no es deuda; nunca baja el teorico de lo que ya cumplio.
        static int Cubierto(DiaLiquidado d, int teorico, int cumplido)
        {
            int c = teorico > 0 ? d.Fila.MinutosJustificados : 0;
            return c > 0 ? Math.Max(Math.Min(teorico, cumplido), teorico - c) : teorico;
        }
        dias = dias.Select(d => d with
        {
            Saldo = new DiaSaldo
            {
                Fecha = d.Fila.Fecha, Horas = d.Horas, Trabajado = d.Fila.Dia?.MinutosTrabajados ?? 0,
                Normales = d.Horas is { Incompleto: false } hn ? hn.Minutos(ConceptoNormales) : null,
                // Sin certificado ni novedad su jornada es deuda; con una de tope en horas sin fichar, lo que el tope no cubre.
                Falta = d.Fila.Estado == TipoEstado.NoVino || d.Fila.JustificacionConTope && d.Fila.Dia is not { MinutosTrabajados: > 0 },
                // El sabado compensable, solo cuando ya paso: hasta entonces la persona todavia puede venir.
                Compensable = d.Fila.Jornada?.Compensable == true && d.Fila.Fecha <= hoy,
                // Solo los dias que le toca trabajar (o compensables): no los francos, feriados, dias con novedad ni optativos.
                Teorico = Cubierto(d, (d.Fila.Laborable || d.Fila.Jornada?.Compensable == true && !deNoche.Contains((d.Fila.Empleado.Id, Lunes(d.Fila.Fecha))))
                          && (d.Fila.Justificacion == null || d.Fila.JustificacionConTope) && d.Fila.Feriado == null && !VisperaDeNoche(d)
                    ? SaldoHoras.Teorico(d.Fila.HorarioDelDia, d.Fila.Jornada, cfg.DescansoIncluidoMinutos, ConceptoNormales, cfg.HorasJornadaConDescanso * 60) : 0,
                    d.Horas is { Incompleto: false } hc ? hc.Minutos(ConceptoNormales) : d.Fila.Dia?.MinutosTrabajados ?? 0),
            },
        }).ToList();
        foreach (var g in dias.GroupBy(d => d.Fila.Empleado.Id))
        {
            // El sabado compensable se descuenta de las extras de su semana siempre; el banco de horas, desde que corre.
            SaldoHoras.CompensarSemana(g.Where(d => !porPeriodo || d.Fila.Fecha >= desde && d.Fila.Fecha <= hasta).Select(d => d.Saldo!), reglasSaldo);
            if (SaldoDesde is DateOnly desdeSaldo)
                SaldoHoras.Compensar(g.Where(d => d.Fila.Fecha >= desdeSaldo).Select(d => d.Saldo!), reglasSaldo);
        }
        // Antes de que corra el banco de horas no se muestra saldo (solo cuenta lo que cubrio el sabado compensable).
        return dias.Where(d => d.Fila.Fecha >= desde && d.Fila.Fecha <= hasta)
            .Select(d => SaldoDesde is DateOnly s && d.Fila.Fecha >= s || d.Saldo!.CubiertoSemana + d.Saldo.ParaCompensable > 0 ? d : d with { Saldo = null })
            .ToList();
    }

    /// <summary>Desde cuando corre el saldo de horas en el ultimo calculo (null = no se usa).</summary>
    public DateOnly? SaldoDesde { get; private set; }

    /// <summary>Conceptos que aparecen en los dias calculados, en el orden de Cronos (normales primero).</summary>
    public List<Concepto> ConceptosUsados(IEnumerable<DiaLiquidado> dias)
    {
        var usados = dias.Where(d => d.Horas != null).SelectMany(d => d.Horas!.Conceptos.Keys).ToHashSet();
        return Conceptos.Where(c => usados.Contains(c.Id)).ToList();
    }

    public static string Horas(int minutos) => minutos == 0 ? "" : $"{minutos / 60}:{minutos % 60:00}";
}
