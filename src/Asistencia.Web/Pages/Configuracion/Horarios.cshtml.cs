using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class HorariosModel(AsistenciaContext db, Asistencia.Web.Servicios.Alcance alcance) : PageModel
{
    public sealed record Fila(Horario Horario, int Personas);
    public List<Fila> Horarios { get; private set; } = [];
    public Dictionary<int, Concepto> Conceptos { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Conceptos = await db.Conceptos.AsNoTracking().ToDictionaryAsync(c => c.Id);
        var personas = await db.EmpleadoHorarios.Where(x => x.VigenteHasta == null && x.Empleado!.Activo)
            .GroupBy(x => x.HorarioId).Select(g => new { g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad);
        var (asignacion, _) = await alcance.FiltroAsync(); // con el filtro de arriba: los de Central o los de Sucursales
        var horarios = await db.Horarios.AsNoTracking().Include(h => h.Jornadas)
            .Where(h => h.Activo && (asignacion == null || h.AsignacionId == null || h.AsignacionId == asignacion)).ToListAsync();
        Horarios = horarios.Select(h => new Fila(h, personas.GetValueOrDefault(h.Id)))
            .OrderByDescending(f => f.Personas).ThenBy(f => f.Horario.Descripcion).ToList();
    }

    /// <summary>
    /// Cambia un dia entre obligatorio, optativo y compensable (si no viene, sus horas se descuentan de las extras de la
    /// semana). No desvincula el horario de Cronos: es un dato propio de este sistema que la sincronizacion conserva.
    /// </summary>
    public async Task<IActionResult> OnPostDiaAsync(int jornadaId, string tipo)
    {
        var j = await db.Jornadas.FindAsync(jornadaId);
        if (j == null) return NotFound();
        j.Optativa = tipo == "optativo";
        j.Compensable = tipo == "compensable";
        await db.SaveChangesAsync();
        TempData["Mensaje"] = tipo switch
        {
            "optativo" => "Listo: ese día queda como optativo. Si la persona no viene, no figura como ausente.",
            "compensable" => "Listo: ese día queda como compensable. Si la persona no viene, no figura como ausente y sus horas se descuentan de las extras de esa semana.",
            _ => "Listo: ese día vuelve a ser obligatorio.",
        };
        return RedirectToPage();
    }
}
