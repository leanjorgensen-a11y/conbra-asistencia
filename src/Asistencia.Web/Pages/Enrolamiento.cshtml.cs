using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages;

/// <summary>
/// Orden de enrolamiento de una persona: en que relojes tiene que registrar la cara o la huella, con que numero,
/// y si ya quedo (se confirma sola con la primera fichada en ese reloj). Se puede imprimir.
/// </summary>
public class EnrolamientoModel(AsistenciaContext db, Alcance alcance, Enrolamientos enrolamientos) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public Empleado Empleado { get; private set; } = null!;
    public List<EmpleadoReloj> Pedidos { get; private set; } = [];
    public List<Reloj> OtrosRelojes { get; private set; } = [];
    /// <summary>
    /// Relojes donde ya esta (ultima lectura de la lista de cada reloj) sin estar en la orden: enrolados antes de Asis, en la
    /// epoca de Cronos, o directo en el reloj.
    /// </summary>
    public List<RelojEnrolado> YaEnrolada { get; private set; } = [];
    public string? Horario { get; private set; }
    /// <summary>Lo que Asis tiene guardado de la persona y puede copiar a los relojes (cara, huellas, tarjeta, clave).</summary>
    public List<string> EnAsis { get; private set; } = [];
    /// <summary>Copias desde Asis por reloj, la mas reciente primero.</summary>
    public ILookup<int, RelojCopia> Copias { get; private set; } = Array.Empty<RelojCopia>().ToLookup(c => c.RelojId);

    public async Task<IActionResult> OnGetAsync()
    {
        await enrolamientos.ConfirmarConFichadasAsync(Id);
        var e = await db.Empleados.AsNoTracking().Include(x => x.Seccion).FirstOrDefaultAsync(x => x.Id == Id);
        if (e == null) return NotFound();
        Empleado = e;
        Pedidos = await db.EmpleadoRelojes.AsNoTracking().Include(x => x.Reloj).Where(x => x.EmpleadoId == Id).OrderBy(x => x.Reloj!.Nombre).ToListAsync();
        var usados = Pedidos.Select(p => p.RelojId).ToList();
        YaEnrolada = await db.RelojEnrolados.AsNoTracking().Include(x => x.Reloj)
            .Where(x => x.NumeroReloj == e.NumeroReloj && x.Reloj!.Activo && !usados.Contains(x.RelojId)).OrderBy(x => x.Reloj!.Nombre).ToListAsync();
        usados.AddRange(YaEnrolada.Select(x => x.RelojId));
        OtrosRelojes = await db.Relojes.AsNoTracking().Where(r => r.Activo && !usados.Contains(r.Id)).OrderBy(r => r.Nombre).ToListAsync();
        EnAsis = (await db.PlantillasBiometricas.AsNoTracking().Where(p => p.EmpleadoId == Id && p.Datos.Length > 0).Select(p => new { p.Tipo, p.Indice }).ToListAsync())
            .Select(p => PlanCopias.Respaldo(p.Tipo, p.Indice)).OfType<int>().Order().Select(PlanCopias.Nombre).Distinct().ToList();
        Copias = (await db.RelojCopias.AsNoTracking().Where(c => c.EmpleadoId == Id).OrderByDescending(c => c.Id).ToListAsync()).ToLookup(c => c.RelojId);
        Horario = await db.EmpleadoHorarios.AsNoTracking().Where(x => x.EmpleadoId == Id && x.VigenteHasta == null)
            .Select(x => x.Horario!.Descripcion).FirstOrDefaultAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAgregarAsync(List<int> relojes)
    {
        if (!await db.Empleados.AnyAsync(e => e.Id == Id)) return NotFound();
        var ya = await db.EmpleadoRelojes.Where(x => x.EmpleadoId == Id).Select(x => x.RelojId).ToListAsync();
        var nuevos = await db.Relojes.Where(r => r.Activo && relojes.Contains(r.Id) && !ya.Contains(r.Id)).Select(r => r.Id).ToListAsync();
        foreach (var r in nuevos)
            db.EmpleadoRelojes.Add(new EmpleadoReloj { EmpleadoId = Id, RelojId = r, PedidoEn = DateTime.Now, PedidoPor = alcance.NombreUsuario });
        await db.SaveChangesAsync();
        await enrolamientos.PedirCopiasAsync(Id, alcance.NombreUsuario);
        TempData[nuevos.Count > 0 ? "Mensaje" : "Error"] = nuevos.Count > 0 ? "Listo: se agregó a la orden de enrolamiento." : "Marcá al menos un reloj.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostMarcarAsync(int reloj)
    {
        var p = await db.EmpleadoRelojes.FirstOrDefaultAsync(x => x.EmpleadoId == Id && x.RelojId == reloj);
        if (p == null) return NotFound();
        if (p.EnroladoEn == null) { p.EnroladoEn = DateTime.Now; p.MarcadoPor = alcance.NombreUsuario; await db.SaveChangesAsync(); }
        TempData["Mensaje"] = "Listo: quedó marcado como enrolado.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostQuitarAsync(int reloj)
    {
        var p = await db.EmpleadoRelojes.FirstOrDefaultAsync(x => x.EmpleadoId == Id && x.RelojId == reloj);
        if (p != null) { db.EmpleadoRelojes.Remove(p); await db.SaveChangesAsync(); }
        TempData["Mensaje"] = "Listo: se quitó ese reloj de la orden.";
        return RedirectToPage(new { Id });
    }
}
