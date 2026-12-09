using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Sanciones;

/// <summary>La sancion para imprimir y que la persona la firme (notificacion), con el texto completo.</summary>
public class ImprimirModel(AsistenciaContext db, Alcance alcance) : PageModel
{
    public Sancion Sancion { get; private set; } = null!;
    public Empleado Empleado { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await db.Sanciones.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        var e = await (await alcance.PermitidosAsync()).Include(x => x.Seccion).FirstOrDefaultAsync(x => x.Id == s.EmpleadoId);
        if (e == null) return NotFound();
        Sancion = s; Empleado = e;
        return Page();
    }
}
