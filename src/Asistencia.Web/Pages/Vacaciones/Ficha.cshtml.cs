using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Vacaciones;

/// <summary>Vacaciones de una persona: saldos por año, tomas con su recibo, ajustes y liquidacion por baja.</summary>
public class FichaModel(AsistenciaContext db, Alcance alcance, Servicios.Vacaciones vacaciones) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public Empleado Empleado { get; private set; } = null!;
    public List<VacacionSaldo> Saldos { get; private set; } = [];
    public SortedDictionary<int, int> Disponibles { get; private set; } = [];
    public Dictionary<int, int> Tomado { get; private set; } = [];
    public List<VacacionPeriodo> Periodos { get; private set; } = [];
    public HashSet<int> ConReciboFirmado { get; private set; } = [];
    public int DisponibleTotal => Disponibles.Values.Where(v => v > 0).Sum();

    private async Task<Empleado?> EmpleadoAsync() =>
        await (await alcance.PermitidosAsync()).Include(e => e.Seccion).FirstOrDefaultAsync(e => e.Id == Id);

    public async Task<IActionResult> OnGetAsync()
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        Empleado = e;
        // El año actual se muestra desde la acreditacion (1/10); los anteriores, siempre.
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        await vacaciones.AsegurarSaldosAsync(e, hoy < new DateOnly(hoy.Year, 10, 1) ? hoy.Year - 1 : hoy.Year);
        Saldos = await db.VacacionSaldos.AsNoTracking().Where(s => s.EmpleadoId == Id).OrderByDescending(s => s.Anio).ToListAsync();
        Disponibles = await vacaciones.DisponiblesAsync(Id);
        Periodos = await db.VacacionPeriodos.AsNoTracking().Include(p => p.Imputaciones).Where(p => p.EmpleadoId == Id)
            .OrderByDescending(p => p.Desde ?? DateOnly.MaxValue).ThenByDescending(p => p.Id).ToListAsync();
        Tomado = Periodos.Where(p => p.AnuladoEn == null).SelectMany(p => p.Imputaciones).GroupBy(i => i.Anio).ToDictionary(g => g.Key, g => g.Sum(i => i.Dias));
        var ids = Periodos.Select(p => p.Id).ToList();
        ConReciboFirmado = (await db.VacacionRecibos.Where(r => ids.Contains(r.PeriodoId)).Select(r => r.PeriodoId).ToListAsync()).ToHashSet();
        return Page();
    }

    /// <summary>Vista previa de una toma (la pantalla la pide mientras se eligen las fechas).</summary>
    public async Task<IActionResult> OnGetPreviaAsync(DateOnly desde, DateOnly hasta, int? periodo)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        var p = await vacaciones.PreviaAsync(e, desde, hasta, periodo);
        return new JsonResult(new { dias = p.DiasHabiles, detalle = p.Detalle.Select(d => new { anio = d.Anio, dias = d.Dias }), error = p.Error });
    }

    public async Task<IActionResult> OnPostTomarAsync(DateOnly desde, DateOnly hasta, string? observacion)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        var (p, error) = await vacaciones.RegistrarTomaAsync(e, desde, hasta, observacion);
        if (error != null) { TempData["Error"] = error; return RedirectToPage(new { Id }); }
        TempData["Mensaje"] = $"Listo: vacaciones del {desde:dd/MM} al {hasta:dd/MM} ({p!.DiasHabiles} días hábiles), recibo {p.NumeroRecibo}. Ya figura en el fichero.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostCobrarAsync(int dias, string? observacion)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        var (p, error) = await vacaciones.CobrarAsync(e, dias, observacion);
        TempData[error == null ? "Mensaje" : "Error"] = error
            ?? $"Listo: se descontaron {dias} {(dias == 1 ? "día" : "días")} para cobrar, recibo {p!.NumeroRecibo}. No se cargó nada en el fichero.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostCompensarAsync(int dias, string? observacion)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        var (p, error) = await vacaciones.CompensarHorasAsync(e, dias, observacion);
        TempData[error == null ? "Mensaje" : "Error"] = error
            ?? $"Listo: se descontaron {dias} {(dias == 1 ? "día" : "días")} para compensar horas adeudadas, recibo {p!.NumeroRecibo}. No se cargó nada en el fichero.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostEditarAsync(int periodo, DateOnly desde, DateOnly hasta, string? observacion)
    {
        var e = await EmpleadoAsync();
        var p = await db.VacacionPeriodos.FirstOrDefaultAsync(x => x.Id == periodo && x.EmpleadoId == Id && x.AnuladoEn == null && x.Tipo == TipoPeriodoVacaciones.Toma);
        if (e == null || p == null) return NotFound();
        var error = await vacaciones.EditarTomaAsync(p, e, desde, hasta, observacion);
        TempData[error == null ? "Mensaje" : "Error"] = error ?? $"Listo: la toma quedó del {desde:dd/MM} al {hasta:dd/MM} ({p.DiasHabiles} días hábiles).";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostAnularAsync(int periodo)
    {
        var p = await db.VacacionPeriodos.FirstOrDefaultAsync(x => x.Id == periodo && x.EmpleadoId == Id && x.AnuladoEn == null);
        if (p == null || await EmpleadoAsync() == null) return NotFound();
        await vacaciones.AnularAsync(p);
        TempData["Mensaje"] = $"Listo: se anuló el recibo {p.NumeroRecibo}. Los días vuelven al saldo" + (p.NovedadId != null ? " y el fichero vuelve a pedir fichadas esos días." : ".");
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostAjustarAsync(int anio, int dias)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        if (dias is < 0 or > 60 || anio < 1950 || anio > DateTime.Today.Year + 1) { TempData["Error"] = "Revisá el año y los días (entre 0 y 60)."; return RedirectToPage(new { Id }); }
        await vacaciones.AjustarAsync(e, anio, dias);
        TempData["Mensaje"] = $"Listo: el saldo de {anio} quedó en {dias} días (ajuste registrado).";
        return RedirectToPage(new { Id });
    }

    /// <summary>Ingreso real y antiguedad reconocida (propios de este sistema: Cronos no los cambia).</summary>
    public async Task<IActionResult> OnPostFechasAsync(DateOnly? fechaIngreso, DateOnly? fechaReconocida)
    {
        if (await EmpleadoAsync() == null) return NotFound();
        var e = await db.Empleados.FirstAsync(x => x.Id == Id);
        e.FechaIngreso = fechaIngreso;
        e.FechaReconocida = fechaReconocida == fechaIngreso ? null : fechaReconocida;
        e.ActualizadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: ingreso {(e.FechaIngreso?.ToString("dd/MM/yyyy") ?? "sin cargar")}"
            + (e.FechaReconocida is DateOnly r ? $", antigüedad reconocida desde el {r:dd/MM/yyyy}" : "")
            + ". Afecta a los años que se acrediten de ahora en más.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostSubirReciboAsync(int periodo, IFormFile? archivo)
    {
        if (await EmpleadoAsync() == null || !await db.VacacionPeriodos.AnyAsync(p => p.Id == periodo && p.EmpleadoId == Id)) return NotFound();
        var (a, error) = await Comprobantes.LeerAsync(archivo, alcance.NombreUsuario);
        if (error != null || a == null) { TempData["Error"] = error ?? "Elegí el archivo del recibo firmado."; return RedirectToPage(new { Id }); }
        var r = await db.VacacionRecibos.FindAsync(periodo);
        if (r != null) db.VacacionRecibos.Remove(r);
        db.VacacionRecibos.Add(new VacacionRecibo { PeriodoId = periodo, Nombre = a.Nombre, TipoContenido = a.TipoContenido, Contenido = a.Contenido, SubidoPor = a.SubidoPor, SubidoEn = a.SubidoEn });
        await db.SaveChangesAsync();
        TempData["Mensaje"] = "Listo: se guardó el recibo firmado.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnGetReciboFirmadoAsync(int periodo)
    {
        if (await EmpleadoAsync() == null) return NotFound();
        var r = await db.VacacionRecibos.AsNoTracking().FirstOrDefaultAsync(x => x.PeriodoId == periodo && x.Periodo!.EmpleadoId == Id);
        if (r == null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(r.Contenido, r.TipoContenido);
    }

    public async Task<IActionResult> OnGetPreviaBajaAsync(DateOnly fecha)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        var disp = await vacaciones.PreviaBajaAsync(e, fecha);
        return new JsonResult(new { total = disp.Values.Where(v => v > 0).Sum(), detalle = disp.Where(x => x.Value > 0).Select(x => new { anio = x.Key, dias = x.Value }) });
    }

    public async Task<IActionResult> OnPostLiquidarAsync(DateOnly fecha)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        var (p, error) = await vacaciones.LiquidarBajaAsync(e, fecha);
        TempData[error == null ? "Mensaje" : "Error"] = error ?? $"Listo: se liquidaron {p!.DiasHabiles} días pendientes, recibo {p.NumeroRecibo}.";
        return RedirectToPage(new { Id });
    }
}
