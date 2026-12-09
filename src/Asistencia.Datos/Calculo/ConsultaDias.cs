using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Datos.Calculo;

public sealed record DiaEmpleado(int EmpleadoId, DiaFichado Dia, string? HorarioCodigo);

/// <summary>
/// Arma los dias fichados de un grupo de empleados en un rango de fechas, a partir de
/// v_fichadas_efectivas y de las novedades horarias. Resuelve el horario de cada fecha
/// (cambio de horario por novedad o, si no hay, el habitual) para saber donde corta el dia.
/// </summary>
public sealed class ConsultaDias(AsistenciaContext db)
{
    public async Task<List<DiaEmpleado>> ArmarAsync(IReadOnlyCollection<int> empleados, DateOnly desde, DateOnly hasta,
        ReglasArmado? reglas = null, CancellationToken ct = default)
    {
        if (empleados.Count == 0) return [];
        // Margen: se lee una semana antes y dos dias despues para emparejar bien los turnos que cruzan la medianoche. Con
        // pocos dias, en una semana de turno tarde (14:53 a 00:00) la primera fichada leida puede ser la salida de las
        // 00:00 de un turno que empezo antes del margen, y todo se empareja corrido (salida con entrada). Una semana asegura
        // un fin de semana en el medio: el hueco largo vuelve a arrancar el emparejado bien.
        var inicio = desde.AddDays(-7).ToDateTime(TimeOnly.MinValue);
        var fin = hasta.AddDays(2).ToDateTime(TimeOnly.MinValue);

        var marcas = (await db.FichadasEfectivas.AsNoTracking()
                .Where(f => empleados.Contains(f.EmpleadoId) && f.FechaHora >= inicio && f.FechaHora < fin)
                .Select(f => new { f.EmpleadoId, f.FechaHora, f.Origen, f.OrigenId, f.RelojId, f.Evento })
                .ToListAsync(ct))
            .ToLookup(f => f.EmpleadoId, f => new Marca(f.FechaHora, f.Origen, f.OrigenId, f.RelojId, f.Evento));

        var novedadesHorarias = (await db.NovedadesHorarias.AsNoTracking()
                .Where(n => empleados.Contains(n.EmpleadoId) && n.AnuladaEn == null && n.Desde < fin && n.Hasta > inicio)
                .ToListAsync(ct))
            .ToLookup(n => n.EmpleadoId, n => new IntervaloJustificado(n.Id, n.Desde, n.Hasta, n.JustificacionId));

        var horarios = new ResolutorHorarios(db);
        await horarios.CargarAsync(empleados, desde.AddDays(-1), hasta.AddDays(1), ct);

        var resultado = new List<DiaEmpleado>();
        var ahora = DateTime.Now; // hora local, como las fichadas: el dia en curso puede terminar con una entrada abierta
        foreach (var id in empleados)
        {
            var dias = ArmadorJornadas.Armar(marcas[id], novedadesHorarias[id].ToList(), reglas, ahora);
            resultado.AddRange(dias.Where(d => d.Fecha >= desde && d.Fecha <= hasta)
                .Select(d => new DiaEmpleado(id, d, horarios.Horario(id, d.Fecha)?.Codigo)));
        }
        return resultado;
    }
}

/// <summary>
/// Horario que rige para un empleado en una fecha: un cambio de horario por novedad (tipo H)
/// tiene prioridad sobre el horario habitual vigente (empleado_horarios).
/// </summary>
public sealed class ResolutorHorarios(AsistenciaContext db)
{
    private Dictionary<int, Horario> horarios = [];
    private ILookup<int, EmpleadoHorario> habituales = Enumerable.Empty<EmpleadoHorario>().ToLookup(x => 0);
    private List<(Novedad Novedad, int[] Empleados)> cambios = [];
    private HashSet<int> conceptosNormales = [];

    public async Task CargarAsync(IReadOnlyCollection<int> empleados, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        horarios = await db.Horarios.AsNoTracking().Include(h => h.Jornadas).ToDictionaryAsync(h => h.Id, ct);
        conceptosNormales = (await db.Conceptos.AsNoTracking().Where(c => c.Codigo.StartsWith("hNor")).Select(c => c.Id).ToListAsync(ct)).ToHashSet();
        habituales = (await db.EmpleadoHorarios.AsNoTracking()
                .Where(x => empleados.Contains(x.EmpleadoId) && x.VigenteDesde <= hasta && (x.VigenteHasta == null || x.VigenteHasta >= desde))
                .ToListAsync(ct))
            .ToLookup(x => x.EmpleadoId);
        cambios = (await db.Novedades.AsNoTracking()
                .Where(n => n.Tipo == TipoNovedad.CambioHorario && n.HorarioId != null && n.AnuladaEn == null && n.Desde <= hasta && n.Hasta >= desde
                            && n.Empleados.Any(e => empleados.Contains(e.Id)))
                .Select(n => new { Novedad = n, Empleados = n.Empleados.Select(e => e.Id).ToArray() })
                .ToListAsync(ct))
            .Select(x => (x.Novedad, x.Empleados)).ToList();
    }

    public Horario? Horario(int empleadoId, DateOnly fecha) => Resolver(empleadoId, fecha).Horario;

    public Jornada? Jornada(int empleadoId, DateOnly fecha)
    {
        var (horario, inicioCiclo) = Resolver(empleadoId, fecha);
        return horario?.JornadaDelDia(fecha, inicioCiclo);
    }

    /// <summary>
    /// Horario de la fecha y, para los rotativos, el dia en que arranca su ciclo. Un cambio de horario que ese dia no pide
    /// horas normales (el sabado del FLEXIBLE Noche solo paga extras) no borra el sabado compensable del horario habitual:
    /// la semana de noche igual debe las 4 h del sabado, como en Cronos.
    /// </summary>
    private (Horario? Horario, DateOnly? InicioCiclo) Resolver(int empleadoId, DateOnly fecha)
    {
        int dia = ((int)fecha.DayOfWeek + 6) % 7; // lunes = 0 ... domingo = 6, como DiasSemana (LMMJVSD)
        var vigente = habituales[empleadoId].FirstOrDefault(x => x.VigenteDesde <= fecha && (x.VigenteHasta == null || x.VigenteHasta >= fecha));
        (Horario? Horario, DateOnly? InicioCiclo) habitual = vigente == null ? (null, null)
            : (horarios.GetValueOrDefault(vigente.HorarioId), vigente.InicioRotacion ?? vigente.VigenteDesde);
        var cambio = cambios.LastOrDefault(c => c.Empleados.Contains(empleadoId)
            && c.Novedad.Desde <= fecha && c.Novedad.Hasta >= fecha && c.Novedad.DiasSemana[dia] == '1');
        if (cambio.Novedad?.HorarioId is not int idCambio) return habitual;
        var delCambio = (Horario: horarios.GetValueOrDefault(idCambio), InicioCiclo: (DateOnly?)cambio.Novedad.Desde);
        var jornadaCambio = delCambio.Horario?.JornadaDelDia(fecha, delCambio.InicioCiclo);
        var jornadaHabitual = habitual.Horario?.JornadaDelDia(fecha, habitual.InicioCiclo);
        if (jornadaHabitual is { Compensable: true } && (jornadaCambio == null || !PideNormales(jornadaCambio)))
            return habitual;
        return delCambio;
    }

    private bool PideNormales(Jornada j) => j.Entrada1 != null || (j.Concepto1Id is int c && conceptosNormales.Contains(c));

    /// <summary>
    /// Si ese dia la persona tiene que trabajar: la jornada tiene horario fijo o empieza con horas normales.
    /// Un dia que solo paga horas extras (por ejemplo el domingo del horario flexible) o marcado como
    /// optativo (el sabado de FLX.MD) no es obligatorio.
    /// </summary>
    public bool Laborable(int empleadoId, DateOnly fecha)
    {
        var j = Jornada(empleadoId, fecha);
        return j != null && !j.Optativa && !j.Compensable && PideNormales(j);
    }
}
