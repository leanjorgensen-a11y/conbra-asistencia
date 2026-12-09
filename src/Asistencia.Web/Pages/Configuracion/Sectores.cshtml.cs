using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class SectoresModel(AsistenciaContext db, Asistencia.Web.Servicios.Alcance alcance) : PageModel
{
    public sealed record Fila(Seccion Seccion, int Activos);
    public List<Fila> Sectores { get; private set; } = [];
    public List<Asignacion> Asignaciones { get; private set; } = [];
    /// <summary>Asignacion elegida arriba: la que se propone para un sector nuevo.</summary>
    public int? AsignacionFiltro { get; private set; }

    public async Task OnGetAsync()
    {
        var activos = await db.Empleados.Where(e => e.Activo && e.SeccionId != null)
            .GroupBy(e => e.SeccionId!.Value).Select(g => new { g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad);
        var (asignacion, _) = await alcance.FiltroAsync();
        AsignacionFiltro = asignacion;
        Asignaciones = (await alcance.AsignacionesPermitidasAsync()).OrderBy(a => a.Nombre).ToList();
        var permitidas = (await alcance.AsignacionesPermitidasAsync()).Select(a => a.Id).ToList();
        Sectores = (await db.Secciones.AsNoTracking().Include(s => s.Asignacion)
                .Where(s => s.AsignacionId == null || (asignacion == null ? permitidas.Contains(s.AsignacionId.Value) : s.AsignacionId == asignacion)).ToListAsync())
            .Select(s => new Fila(s, activos.GetValueOrDefault(s.Id)))
            .OrderBy(f => f.Seccion.EsBaja).ThenByDescending(f => f.Activos).ToList();
    }

    /// <summary>
    /// Sector nuevo, para lo que no viene de Cronos (un local nuevo, otra empresa del Grupo). Se maneja desde este sistema; el
    /// horario y desde cuando ficha se eligen despues, en su pantalla.
    /// </summary>
    public async Task<IActionResult> OnPostAgregarAsync(string? codigo, string? descripcion, int? asignacionId)
    {
        codigo = codigo?.Trim().ToUpperInvariant();
        descripcion = descripcion?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(codigo) || codigo.Length > 20 || string.IsNullOrEmpty(descripcion) || descripcion.Length > 60)
            TempData["Error"] = "Completá el código (hasta 20 letras) y el nombre (hasta 60).";
        else if (await db.Secciones.AnyAsync(s => s.Codigo == codigo))
            TempData["Error"] = $"Ya existe un sector con el código {codigo}.";
        else if ((asignacionId != null && !await db.Asignaciones.AnyAsync(a => a.Id == asignacionId && a.Activa)) || !await alcance.PuedeAsignarAAsync(asignacionId))
            TempData["Error"] = "Elegí una asignación válida.";
        else
        {
            var s = new Seccion { Codigo = codigo, Descripcion = descripcion, AsignacionId = asignacionId, SincronizaCronos = false };
            db.Secciones.Add(s);
            await db.SaveChangesAsync();
            TempData["Mensaje"] = $"Listo: se agregó el sector {descripcion}. Elegí su horario y, si corresponde, desde cuándo ficha en Asis.";
            return RedirectToPage("SectorEditar", new { id = s.Id });
        }
        return RedirectToPage();
    }
}
