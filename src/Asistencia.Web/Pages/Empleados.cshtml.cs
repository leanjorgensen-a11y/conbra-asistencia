using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages;

public class EmpleadosModel(AsistenciaContext db, Alcance alcance, Bajas bajas, ConfiguracionSistema configuracion,
    IAuthorizationService autorizacion, Enrolamientos enrolamientos, Auditor auditoria, Traslados traslados) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    [BindProperty(SupportsGet = true)] public int? Seccion { get; set; }
    [BindProperty(SupportsGet = true)] public bool IncluirBajas { get; set; }
    /// <summary>Filtro por asignacion; 0 = sin asignar.</summary>
    [BindProperty(SupportsGet = true)] public int? Asignacion { get; set; }
    /// <summary>Solo activos que no fichan hace mas de MesesSinActividad (candidatos a dar de baja).</summary>
    [BindProperty(SupportsGet = true)] public bool SinActividad { get; set; }

    public List<Seccion> Secciones { get; private set; } = [];
    public List<Asignacion> Asignaciones { get; private set; } = [];
    public List<Empleado> Empleados { get; private set; } = [];
    public Dictionary<int, DateTime> UltimaFichada { get; private set; } = [];
    /// <summary>Con que ficha cada persona segun lo guardado en Asis (cara, huella, tarjeta, clave).</summary>
    public Dictionary<int, HashSet<string>> Metodos { get; private set; } = [];
    public int MesesSinActividad { get; private set; }
    public bool PuedeDarDeBaja { get; private set; }
    /// <summary>Altas que todavia no estan enroladas en algun reloj de su orden.</summary>
    public List<(Empleado Empleado, List<string> Relojes)> EnrolamientosPendientes { get; private set; } = [];

    public async Task OnGetAsync()
    {
        PuedeDarDeBaja = (await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded;
        if (PuedeDarDeBaja)
        {
            await enrolamientos.ConfirmarConFichadasAsync();
            // Solo los que se ven con el filtro global (VER: Central, Sucursales...) y los permisos de quien mira.
            var visibles = (await alcance.EmpleadosAsync()).Select(e => e.Id);
            EnrolamientosPendientes = (await db.EmpleadoRelojes.AsNoTracking().Include(x => x.Empleado).Include(x => x.Reloj)
                    .Where(x => x.EnroladoEn == null && x.Empleado!.Activo && visibles.Contains(x.EmpleadoId)).ToListAsync())
                .GroupBy(x => x.EmpleadoId)
                .Select(g => (g.First().Empleado!, g.Select(x => x.Reloj!.Nombre).Order().ToList()))
                .OrderBy(x => x.Item1.Apellido).ToList();
        }
        MesesSinActividad = (await configuracion.ObtenerAsync()).MesesSinActividad;
        Secciones = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        Asignaciones = (await alcance.AsignacionesPermitidasAsync()).OrderBy(a => a.Nombre).ToList();
        var q = (await alcance.EmpleadosAsync()).Include(e => e.Seccion).Include(e => e.Asignacion).AsQueryable();
        if (Asignacion == 0) q = q.Where(e => e.AsignacionId == null);
        else if (Asignacion != null) q = q.Where(e => e.AsignacionId == Asignacion);
        if (!IncluirBajas || SinActividad) q = q.Where(e => e.Activo);
        if (SinActividad) q = q.Where(e => !e.NoFicha);
        if (Seccion != null) q = q.Where(e => e.SeccionId == Seccion);
        if (!string.IsNullOrWhiteSpace(Buscar))
        {
            var b = Buscar.Trim();
            q = int.TryParse(b, out var n)
                ? q.Where(e => e.NumeroReloj == n || e.Legajo!.Contains(b))
                : q.Where(e => EF.Functions.ILike(e.Apellido + " " + e.Nombre, "%" + b + "%"));
        }
        var empleados = await q.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).ToListAsync();
        var ids = empleados.Select(e => e.Id).ToList();
        UltimaFichada = await db.UltimasFichadasAsync(ids);
        if (SinActividad)
        {
            var limite = DateTime.Today.AddMonths(-MesesSinActividad);
            empleados = empleados.Where(e => !UltimaFichada.TryGetValue(e.Id, out var u) || u < limite).ToList();
        }
        Empleados = empleados.Take(500).ToList();
        var mostrados = Empleados.Select(e => e.Id).ToList();
        Metodos = (await db.PlantillasBiometricas.Where(p => mostrados.Contains(p.EmpleadoId) && p.Datos.Length > 0).Select(p => new { p.EmpleadoId, p.Tipo }).Distinct().ToListAsync())
            .GroupBy(p => p.EmpleadoId).ToDictionary(g => g.Key, g => g.Select(p => p.Tipo).ToHashSet());
    }

    public async Task<IActionResult> OnPostDarDeBajaAsync(List<int> ids, DateOnly fecha, string? motivo)
    {
        if (!(await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded) return Forbid();
        if (ids.Count == 0) TempData["Error"] = "Marcá al menos una persona.";
        else if (string.IsNullOrWhiteSpace(motivo)) TempData["Error"] = "Para dar de baja hay que indicar el motivo.";
        else if (fecha > DateOnly.FromDateTime(DateTime.Today)) TempData["Error"] = "La fecha de baja no puede ser posterior a hoy.";
        else
        {
            int n = await bajas.DarDeBajaAsync(ids, fecha, motivo.Trim());
            TempData["Mensaje"] = $"Listo: se {(n == 1 ? "dio de baja a 1 persona" : $"dieron de baja {n} personas")} desde el {fecha:dd/MM/yyyy}.";
        }
        return RedirectToPage(new { Buscar, Seccion, IncluirBajas, SinActividad, Asignacion });
    }

    /// <summary>Asigna (Central, Sucursales...) a las personas marcadas: corrige la asignacion actual (un traslado se hace desde la ficha).</summary>
    public async Task<IActionResult> OnPostAsignarAsync(List<int> ids, int? asignarA)
    {
        if (!(await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded) return Forbid();
        var asignacion = asignarA == null || !await alcance.PuedeAsignarAAsync(asignarA) ? null : await db.Asignaciones.FirstOrDefaultAsync(a => a.Id == asignarA && a.Activa);
        if (ids.Count == 0) TempData["Error"] = "Marcá al menos una persona.";
        else if (asignacion == null) TempData["Error"] = "Elegí la asignación.";
        else
        {
            var visibles = await (await alcance.PermitidosAsync()).Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToListAsync();
            int n = await db.Empleados.Where(e => visibles.Contains(e.Id))
                .ExecuteUpdateAsync(x => x.SetProperty(e => e.AsignacionId, asignacion.Id).SetProperty(e => e.ActualizadoEn, DateTime.UtcNow));
            await traslados.CorregirAsync(visibles, asignacion.Id);
            await db.SaveChangesAsync();
            await auditoria.RegistrarAsync(AccionesAuditoria.Modificacion, $"Asignación masiva: {n} personas a {asignacion.Nombre}.", "empleados", cambios: new { AsignacionId = asignacion.Id, Empleados = visibles });
            TempData["Mensaje"] = $"Listo: {(n == 1 ? "1 persona quedó" : $"{n} personas quedaron")} en {asignacion.Nombre}.";
        }
        return RedirectToPage(new { Buscar, Seccion, IncluirBajas, SinActividad, Asignacion });
    }
}
