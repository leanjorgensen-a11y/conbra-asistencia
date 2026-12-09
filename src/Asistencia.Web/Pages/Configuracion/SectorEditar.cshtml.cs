using System.ComponentModel.DataAnnotations;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class SectorEditarModel(AsistenciaContext db, Asistencia.Web.Servicios.FichaPorSector fichaPorSector, Asistencia.Web.Servicios.Alcance alcance) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    [BindProperty, Required(ErrorMessage = "Falta el nombre."), StringLength(60)] public string Descripcion { get; set; } = "";
    [BindProperty] public bool EsBaja { get; set; }
    [BindProperty] public bool SinAvisoTurnoLargo { get; set; }
    [BindProperty, StringLength(500)] public string? OtrosNombres { get; set; }
    [BindProperty] public int? AsignacionId { get; set; }
    public List<Asignacion> Asignaciones { get; private set; } = [];
    public Seccion Sector { get; private set; } = null!;
    public List<Horario> Horarios { get; private set; } = [];
    /// <summary>Gente activa del sector: total, "No ficha" y, de esos, cuantos tienen legajo (los que pueden pasar a fichar).</summary>
    public (int Activos, int NoFichan, int ConLegajo) Gente { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await db.Secciones.FindAsync(Id);
        if (s == null) return NotFound();
        Sector = s; Descripcion = s.Descripcion; EsBaja = s.EsBaja; SinAvisoTurnoLargo = s.SinAvisoTurnoLargo; OtrosNombres = s.OtrosNombres; AsignacionId = s.AsignacionId;
        Asignaciones = await db.Asignaciones.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync();
        await CargarFichaAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var s = await db.Secciones.FindAsync(Id);
        if (s == null) return NotFound();
        Sector = s;
        Asignaciones = await db.Asignaciones.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync();
        if (AsignacionId != null && !Asignaciones.Any(a => a.Id == AsignacionId)) ModelState.AddModelError(nameof(AsignacionId), "Elegí una asignación válida.");
        await CargarFichaAsync();
        if (!ModelState.IsValid) return Page();
        s.AsignacionId = AsignacionId;
        s.Descripcion = Descripcion.Trim();
        s.EsBaja = EsBaja;
        s.SinAvisoTurnoLargo = SinAvisoTurnoLargo;
        s.OtrosNombres = string.IsNullOrWhiteSpace(OtrosNombres) ? null
            : string.Join(", ", OtrosNombres.Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        s.SincronizaCronos = false; // Cronos deja de pisar el nombre
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: se guardó el sector {s.Descripcion}.";
        return RedirectToPage("Sectores");
    }

    private async Task CargarFichaAsync()
    {
        var asignacion = await db.Secciones.Where(s => s.Id == Id).Select(s => s.AsignacionId).FirstOrDefaultAsync();
        Horarios = await alcance.HorariosAsync(asignacion, usarFiltro: false);
        var gente = await db.Empleados.AsNoTracking().Where(e => e.SeccionId == Id && e.Activo).Select(e => new { e.NoFicha, e.Legajo }).ToListAsync();
        Gente = (gente.Count, gente.Count(g => g.NoFicha), gente.Count(g => g.NoFicha && int.TryParse(g.Legajo, out var l) && l > 0));
    }

    /// <summary>Horario habitual del sector y, si se indica la fecha, habilita a su gente para fichar en Asis.</summary>
    public async Task<IActionResult> OnPostFichaAsync(int? horarioId, bool sabadoIngles, DateOnly? desde)
    {
        if (horarioId != null && !await db.Horarios.AnyAsync(h => h.Id == horarioId && h.Activo)) { TempData["Error"] = "Elegí un horario válido."; return RedirectToPage(new { Id }); }
        if (desde != null && horarioId == null) { TempData["Error"] = "Para habilitar la fichada en Asis hace falta el horario de la sucursal."; return RedirectToPage(new { Id }); }
        var r = await fichaPorSector.GuardarAsync(Id, horarioId, sabadoIngles, desde);
        if (r == null) return NotFound();
        TempData["Mensaje"] = desde == null ? "Listo: se guardó el horario del sector."
            : $"Listo: ficha en Asis desde el {desde:dd/MM/yyyy}. Pasaron a fichar {r.Habilitados}; {r.HorariosAsignados} con el horario de la sucursal."
              + (r.SinLegajo > 0 ? $" {r.SinLegajo} siguen como No ficha porque no tienen legajo." : "")
              + (r.NumeroOcupado > 0 ? $" {r.NumeroOcupado} no pudieron: su legajo ya es el número de reloj de otra persona (revisalo en Informes → Datos a corregir)." : "");
        return RedirectToPage(new { Id });
    }
}
