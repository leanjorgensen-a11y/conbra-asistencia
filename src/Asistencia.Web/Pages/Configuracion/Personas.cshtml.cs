using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>Personas activas de un sector o con un horario (desde Sectores u Horarios).</summary>
public class PersonasModel(AsistenciaContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }
    [BindProperty(SupportsGet = true)] public int? Horario { get; set; }
    public string Titulo { get; private set; } = "Personas";
    public string VolverA { get; private set; } = "Index";
    public List<Empleado> Personas { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        var q = db.Empleados.AsNoTracking().Include(e => e.Seccion).Where(e => e.Activo);
        if (Sector != null)
        {
            var s = await db.Secciones.FindAsync(Sector);
            if (s == null) return NotFound();
            Titulo = $"Sector {s.Descripcion}";
            VolverA = "Sectores";
            q = q.Where(e => e.SeccionId == Sector);
        }
        else if (Horario != null)
        {
            var h = await db.Horarios.FindAsync(Horario);
            if (h == null) return NotFound();
            Titulo = $"Horario {h.Descripcion}";
            VolverA = "Horarios";
            q = q.Where(e => db.EmpleadoHorarios.Any(x => x.EmpleadoId == e.Id && x.HorarioId == Horario && x.VigenteHasta == null));
        }
        else return RedirectToPage("Index");
        Personas = await q.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).ToListAsync();
        return Page();
    }
}
