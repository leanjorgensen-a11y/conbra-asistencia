using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Vacaciones;

/// <summary>Recibo de vacaciones para imprimir y firmar: dos copias (empleado y empresa) en una hoja.</summary>
public class ReciboModel(AsistenciaContext db, Alcance alcance, Servicios.Vacaciones vacaciones) : PageModel
{
    public VacacionPeriodo Periodo { get; private set; } = null!;
    public Empleado Empleado { get; private set; } = null!;
    public int SaldoRestante { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var p = await db.VacacionPeriodos.AsNoTracking().Include(x => x.Imputaciones).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        var e = await (await alcance.PermitidosAsync()).Include(x => x.Seccion).FirstOrDefaultAsync(x => x.Id == p.EmpleadoId);
        if (e == null) return NotFound();
        Periodo = p; Empleado = e;
        SaldoRestante = (await vacaciones.DisponiblesAsync(e.Id)).Values.Where(v => v > 0).Sum();
        return Page();
    }
}
