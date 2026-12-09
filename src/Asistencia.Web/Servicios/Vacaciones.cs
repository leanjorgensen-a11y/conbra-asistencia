using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>Vista previa de una toma: dias habiles y de que años se descuentan.</summary>
public sealed record PreviaToma(int DiasHabiles, List<(int Anio, int Dias)> Detalle, int Faltante, string? Error);

/// <summary>
/// Modulo de vacaciones (traido de Bragatex RRHH, "Central"): saldos por año, tomas con su recibo y la novedad
/// "Vacaciones" que cada toma genera en el fichero, ajustes y liquidacion por baja. Reglas en CalculoVacaciones.
/// </summary>
public sealed class Vacaciones(AsistenciaContext db, Alcance alcance)
{
    /// <summary>Disponible por año: el saldo (ajustado o generado) menos lo imputado en periodos no anulados.</summary>
    public async Task<SortedDictionary<int, int>> DisponiblesAsync(int empleadoId)
    {
        var saldos = await db.VacacionSaldos.AsNoTracking().Where(s => s.EmpleadoId == empleadoId).ToListAsync();
        var usado = await db.VacacionImputaciones.AsNoTracking()
            .Where(i => i.Periodo!.EmpleadoId == empleadoId && i.Periodo.AnuladoEn == null)
            .GroupBy(i => i.Anio).Select(g => new { g.Key, Dias = g.Sum(i => i.Dias) }).ToDictionaryAsync(x => x.Key, x => x.Dias);
        return new SortedDictionary<int, int>(saldos.ToDictionary(s => s.Anio, s => s.Base - usado.GetValueOrDefault(s.Anio)));
    }

    /// <summary>Disponible total de varias personas (para las listas).</summary>
    public async Task<Dictionary<int, int>> DisponibleTotalAsync(IReadOnlyCollection<int> ids)
    {
        var base_ = await db.VacacionSaldos.AsNoTracking().Where(s => ids.Contains(s.EmpleadoId))
            .GroupBy(s => s.EmpleadoId).Select(g => new { g.Key, Dias = g.Sum(s => s.DiasAjustado ?? s.DiasGenerados) })
            .ToDictionaryAsync(x => x.Key, x => x.Dias);
        var usado = await db.VacacionImputaciones.AsNoTracking().Where(i => ids.Contains(i.Periodo!.EmpleadoId) && i.Periodo.AnuladoEn == null)
            .GroupBy(i => i.Periodo!.EmpleadoId).Select(g => new { g.Key, Dias = g.Sum(i => i.Dias) })
            .ToDictionaryAsync(x => x.Key, x => x.Dias);
        return base_.ToDictionary(x => x.Key, x => x.Value - usado.GetValueOrDefault(x.Key));
    }

    /// <summary>
    /// Crea los saldos que falten desde el año de ingreso hasta anioHasta (o el de la baja). No pisa los existentes.
    /// Solo con la fecha de ingreso real cargada: el alta de Cronos muchas veces es el dia de carga y daria dias de mas o de menos.
    /// </summary>
    public async Task<int> AsegurarSaldosAsync(Empleado e, int anioHasta, bool guardar = true)
    {
        if (e.FechaIngreso is not DateOnly ingreso) return 0;
        if (e.FechaBaja is DateOnly baja && !e.Activo) anioHasta = Math.Min(anioHasta, baja.Year);
        var existentes = await db.VacacionSaldos.Where(s => s.EmpleadoId == e.Id).Select(s => s.Anio).ToListAsync();
        // Con saldos ya cargados (importados de Bragatex) solo se acreditan los años siguientes: la fecha de alta de
        // Cronos no siempre es el ingreso real y rellenar años viejos inventaria dias.
        int desde = existentes.Count > 0 ? existentes.Max() + 1 : ingreso.Year;
        int creados = 0;
        for (int anio = desde; anio <= anioHasta; anio++)
        {
            if (existentes.Contains(anio)) continue;
            var d = CalculoVacaciones.Derecho(ingreso, e.FechaReconocida, anio);
            db.VacacionSaldos.Add(new VacacionSaldo
            {
                EmpleadoId = e.Id, Anio = anio, DiasGenerados = d.Dias, AntiguedadAnios = d.AntiguedadAnios, TipoCalculo = d.Tipo,
                FechaAcreditacion = new DateOnly(anio, 10, 1), CalculadoEn = DateTime.UtcNow,
            });
            creados++;
        }
        if (guardar && creados > 0) await db.SaveChangesAsync();
        return creados;
    }

    /// <summary>Acreditacion anual: genera los saldos que falten de todos, hasta ese año. Idempotente.</summary>
    public async Task<(int Saldos, int Personas, int SinIngreso)> GenerarAcreditacionAsync(int anioHasta)
    {
        var empleados = await db.Empleados.Where(e => e.Activo || e.FechaBaja != null).ToListAsync();
        int saldos = 0, personas = 0;
        foreach (var e in empleados)
        {
            int n = await AsegurarSaldosAsync(e, anioHasta, guardar: false);
            saldos += n; if (n > 0) personas++;
        }
        await db.SaveChangesAsync();
        return (saldos, personas, empleados.Count(e => e.Activo && e.FechaIngreso == null));
    }

    /// <summary>Ajuste auditado del saldo de un año (lo realmente pendiente). Crea el saldo si hace falta.</summary>
    public async Task AjustarAsync(Empleado e, int anio, int diasPendientes)
    {
        var s = await db.VacacionSaldos.FirstOrDefaultAsync(x => x.EmpleadoId == e.Id && x.Anio == anio);
        if (s == null)
        {
            var d = e.FechaIngreso is DateOnly ing ? CalculoVacaciones.Derecho(ing, e.FechaReconocida, anio) : new DerechoVacaciones(0, 0, CalculoVacaciones.Tramo);
            s = db.VacacionSaldos.Add(new VacacionSaldo
            {
                EmpleadoId = e.Id, Anio = anio, DiasGenerados = d.Dias, AntiguedadAnios = d.AntiguedadAnios, TipoCalculo = d.Tipo,
                FechaAcreditacion = new DateOnly(anio, 10, 1), CalculadoEn = DateTime.UtcNow,
            }).Entity;
        }
        s.DiasAjustado = diasPendientes; s.AjustadoEn = DateTime.UtcNow; s.AjustadoPor = alcance.NombreUsuario;
        await db.SaveChangesAsync();
    }

    /// <summary>Feriados que le tocan a la persona (los generales y los de su sector).</summary>
    private async Task<Func<DateOnly, bool>> FeriadosAsync(Empleado e, DateOnly desde, DateOnly hasta)
    {
        var lista = await db.Feriados.AsNoTracking().Where(f => f.Activo && f.Fecha >= desde && f.Fecha <= hasta).ToListAsync();
        var fechas = lista.Where(f => f.AplicaA(e.SeccionId)).Select(f => f.Fecha).ToHashSet();
        return fechas.Contains;
    }

    /// <summary>Cuantos dias habiles son y de que años salen. Excluir = el periodo que se esta editando.</summary>
    public async Task<PreviaToma> PreviaAsync(Empleado e, DateOnly desde, DateOnly hasta, int? excluir = null)
    {
        if (hasta < desde) return new(0, [], 0, "La fecha 'hasta' no puede ser anterior a 'desde'.");
        if (hasta.DayNumber - desde.DayNumber > 120) return new(0, [], 0, "Una toma no puede durar más de 120 días.");
        int dias = CalculoVacaciones.DiasHabiles(desde, hasta, await FeriadosAsync(e, desde, hasta));
        if (dias == 0) return new(0, [], 0, "En esas fechas no hay días hábiles (fin de semana o feriados).");
        var choca = await db.VacacionPeriodos.AsNoTracking().FirstOrDefaultAsync(p => p.EmpleadoId == e.Id && p.AnuladoEn == null
            && p.Tipo == TipoPeriodoVacaciones.Toma && p.Id != excluir && p.Desde <= hasta && p.Hasta >= desde);
        if (choca != null) return new(dias, [], 0, $"Se superpone con la toma del {choca.Desde:dd/MM/yyyy} al {choca.Hasta:dd/MM/yyyy}.");
        // Otra novedad en esos dias (licencia, certificado...): no se pisa sin querer, se corrige primero en la ficha.
        var deVacaciones = db.VacacionPeriodos.Where(p => p.NovedadId != null).Select(p => p.NovedadId);
        var otra = await db.Novedades.AsNoTracking().Include(n => n.Justificacion)
            .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Desde <= hasta && n.Hasta >= desde
                        && n.Empleados.Any(x => x.Id == e.Id) && !deVacaciones.Contains(n.Id) && n.Justificacion!.Descripcion != "VACACIONES")
            .FirstOrDefaultAsync();
        if (otra != null)
            return new(dias, [], 0, $"Esos días ya tienen {EstadoDia.Capitalizar(otra.Justificacion?.Descripcion ?? otra.Descripcion)} del {otra.Desde:dd/MM/yyyy} al {otra.Hasta:dd/MM/yyyy}: corregila primero en la ficha del empleado.");
        await AsegurarSaldosAsync(e, Math.Max(hasta.Year - 1, e.FechaIngreso?.Year ?? hasta.Year));
        var disp = await DisponiblesAsync(e.Id);
        if (excluir is int ex) // al editar, lo que ya descontaba esa toma vuelve a estar disponible
            foreach (var i in await db.VacacionImputaciones.AsNoTracking().Where(i => i.PeriodoId == ex).ToListAsync())
                disp[i.Anio] = disp.GetValueOrDefault(i.Anio) + i.Dias;
        var (detalle, faltante) = CalculoVacaciones.ConsumirFifo(disp, dias);
        return new(dias, detalle, faltante, faltante > 0 ? $"No le alcanza el saldo: son {dias} días hábiles y le faltan {faltante}." : null);
    }

    private async Task<string> SiguienteReciboAsync(int anio)
    {
        var numeros = await db.VacacionPeriodos.Where(p => p.NumeroRecibo != null).Select(p => p.NumeroRecibo!).ToListAsync();
        int max = numeros.Select(n => int.TryParse(n[(n.LastIndexOf('-') + 1)..], out var x) ? x : 0).DefaultIfEmpty(0).Max();
        return $"CEN-{anio}-{max + 1:000000}";
    }

    private async Task<int> JustificacionVacacionesAsync()
    {
        var j = await db.Justificaciones.FirstOrDefaultAsync(x => x.Descripcion == "VACACIONES")
            ?? await db.Justificaciones.FirstOrDefaultAsync(x => x.Codigo == "VAC");
        if (j != null) return j.Id;
        j = db.Justificaciones.Add(new Justificacion { Codigo = "VAC", Descripcion = "VACACIONES", PagaHoras = true }).Entity;
        await db.SaveChangesAsync();
        return j.Id;
    }

    /// <summary>Registra la toma, descuenta los dias (año mas viejo primero) y crea la novedad en el fichero.</summary>
    public async Task<(VacacionPeriodo? Periodo, string? Error)> RegistrarTomaAsync(Empleado e, DateOnly desde, DateOnly hasta, string? observacion)
    {
        var previa = await PreviaAsync(e, desde, hasta);
        if (previa.Error != null) return (null, previa.Error);
        var novedad = new Novedad
        {
            Tipo = TipoNovedad.Justificacion, Descripcion = "VACACIONES", Desde = desde, Hasta = hasta, DiasSemana = "1111111",
            JustificacionId = await JustificacionVacacionesAsync(), Observacion = $"Vacaciones ({previa.DiasHabiles} días hábiles)",
            Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow, SincronizaCronos = false,
            Empleados = [await db.Empleados.FirstAsync(x => x.Id == e.Id)],
        };
        var p = new VacacionPeriodo
        {
            EmpleadoId = e.Id, Tipo = TipoPeriodoVacaciones.Toma, Desde = desde, Hasta = hasta, DiasHabiles = previa.DiasHabiles,
            Observacion = Limpio(observacion), NumeroRecibo = await SiguienteReciboAsync(DateTime.Today.Year),
            Novedad = novedad, CargadoPor = alcance.NombreUsuario, CargadoEn = DateTime.UtcNow,
            Imputaciones = previa.Detalle.Select(d => new VacacionImputacion { Anio = d.Anio, Dias = d.Dias }).ToList(),
        };
        db.VacacionPeriodos.Add(p);
        await db.SaveChangesAsync();
        return (p, null);
    }

    /// <summary>Corrige las fechas de una toma: recalcula los dias y la imputacion, y mueve la novedad.</summary>
    public async Task<string?> EditarTomaAsync(VacacionPeriodo p, Empleado e, DateOnly desde, DateOnly hasta, string? observacion)
    {
        var previa = await PreviaAsync(e, desde, hasta, p.Id);
        if (previa.Error != null) return previa.Error;
        db.VacacionImputaciones.RemoveRange(await db.VacacionImputaciones.Where(i => i.PeriodoId == p.Id).ToListAsync());
        p.Desde = desde; p.Hasta = hasta; p.DiasHabiles = previa.DiasHabiles; p.Observacion = Limpio(observacion);
        p.ModificadoPor = alcance.NombreUsuario; p.ModificadoEn = DateTime.UtcNow;
        foreach (var d in previa.Detalle) db.VacacionImputaciones.Add(new VacacionImputacion { PeriodoId = p.Id, Anio = d.Anio, Dias = d.Dias });
        if (p.NovedadId is int nid && await db.Novedades.FindAsync(nid) is { } n)
        {
            n.Desde = desde; n.Hasta = hasta; n.Observacion = $"Vacaciones ({previa.DiasHabiles} días hábiles)";
        }
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Anula la toma: los dias vuelven al saldo y la novedad del fichero se anula.</summary>
    public async Task AnularAsync(VacacionPeriodo p)
    {
        p.AnuladoEn = DateTime.UtcNow; p.AnuladoPor = alcance.NombreUsuario;
        if (p.NovedadId is int nid && await db.Novedades.FindAsync(nid) is { AnuladaEn: null } n)
        {
            n.AnuladaEn = DateTime.UtcNow; n.AnuladaPor = alcance.NombreUsuario;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Cobro de dias no gozados: descuenta esa cantidad del saldo (año mas viejo primero) con su recibo, sin fechas
    /// y sin novedad en el fichero (la persona sigue trabajando esos dias).
    /// </summary>
    public Task<(VacacionPeriodo? Periodo, string? Error)> CobrarAsync(Empleado e, int dias, string? observacion) =>
        DescontarAsync(e, TipoPeriodoVacaciones.Cobro, "cobra", "cobrar", dias, observacion);

    /// <summary>
    /// Dias que la persona entrega para compensar horas que no trabajo: igual que el cobro (saldo, año mas viejo primero,
    /// con su recibo), sin fechas ni novedad en el fichero.
    /// </summary>
    public Task<(VacacionPeriodo? Periodo, string? Error)> CompensarHorasAsync(Empleado e, int dias, string? observacion) =>
        DescontarAsync(e, TipoPeriodoVacaciones.Compensacion, "entrega", "entregar", dias, observacion);

    private async Task<(VacacionPeriodo? Periodo, string? Error)> DescontarAsync(Empleado e, string tipo, string verbo, string infinitivo, int dias, string? observacion)
    {
        if (dias is < 1 or > 60) return (null, $"Indicá cuántos días {verbo} (entre 1 y 60).");
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        await AsegurarSaldosAsync(e, hoy < new DateOnly(hoy.Year, 10, 1) ? hoy.Year - 1 : hoy.Year);
        var (detalle, faltante) = CalculoVacaciones.ConsumirFifo(await DisponiblesAsync(e.Id), dias);
        if (faltante > 0) return (null, $"No le alcanza el saldo: quiere {infinitivo} {dias} días y le faltan {faltante}.");
        var p = new VacacionPeriodo
        {
            EmpleadoId = e.Id, Tipo = tipo, DiasHabiles = dias,
            Observacion = Limpio(observacion), NumeroRecibo = await SiguienteReciboAsync(hoy.Year),
            CargadoPor = alcance.NombreUsuario, CargadoEn = DateTime.UtcNow,
            Imputaciones = detalle.Select(d => new VacacionImputacion { Anio = d.Anio, Dias = d.Dias }).ToList(),
        };
        db.VacacionPeriodos.Add(p);
        await db.SaveChangesAsync();
        return (p, null);
    }

    /// <summary>Lo que quedaria pendiente al darse de baja en esa fecha: el año de la baja por prorrateo. No escribe nada.</summary>
    public async Task<SortedDictionary<int, int>> PreviaBajaAsync(Empleado e, DateOnly fechaBaja)
    {
        var disp = await DisponiblesAsync(e.Id);
        if (e.FechaIngreso is DateOnly ingreso)
        {
            int imputado = await db.VacacionImputaciones.Where(i => i.Periodo!.EmpleadoId == e.Id && i.Periodo.AnuladoEn == null && i.Anio == fechaBaja.Year)
                .SumAsync(i => (int?)i.Dias) ?? 0;
            disp[fechaBaja.Year] = Math.Max(0, CalculoVacaciones.ProrrateoEgreso(ingreso, fechaBaja) - imputado);
        }
        return disp;
    }

    /// <summary>Liquida todo el saldo pendiente al darse de baja (comprobante sin montos). El año de la baja va prorrateado.</summary>
    public async Task<(VacacionPeriodo? Periodo, string? Error)> LiquidarBajaAsync(Empleado e, DateOnly fechaBaja)
    {
        if (e.FechaIngreso is not DateOnly ingreso) return (null, "Falta la fecha de ingreso real de la persona: cargala en la ficha de vacaciones.");
        if (await db.VacacionPeriodos.AnyAsync(p => p.EmpleadoId == e.Id && p.Tipo == TipoPeriodoVacaciones.Liquidacion && p.AnuladoEn == null))
            return (null, "Ya tiene una liquidación por baja.");
        await AsegurarSaldosAsync(e, fechaBaja.Year - 1);
        await AjustarAsync(e, fechaBaja.Year, CalculoVacaciones.ProrrateoEgreso(ingreso, fechaBaja));
        var disp = await DisponiblesAsync(e.Id);
        var detalle = disp.Where(x => x.Value > 0).ToList();
        var p = new VacacionPeriodo
        {
            EmpleadoId = e.Id, Tipo = TipoPeriodoVacaciones.Liquidacion, DiasHabiles = detalle.Sum(x => x.Value),
            Observacion = $"Liquidación por baja al {fechaBaja:dd/MM/yyyy}", NumeroRecibo = await SiguienteReciboAsync(DateTime.Today.Year),
            CargadoPor = alcance.NombreUsuario, CargadoEn = DateTime.UtcNow,
            Imputaciones = detalle.Select(x => new VacacionImputacion { Anio = x.Key, Dias = x.Value }).ToList(),
        };
        db.VacacionPeriodos.Add(p);
        await db.SaveChangesAsync();
        return (p, null);
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > 500 ? s.Trim()[..500] : s.Trim();
}
