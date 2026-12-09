using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>Asignaciones (Central, Locales...): la lista, cuantos activos tiene cada una y asignar por sector.</summary>
public class AsignacionesModel(AsistenciaContext db, Alcance alcance, Auditor auditoria, Traslados traslados, ConfiguracionSistema configuracion) : PageModel
{
    public sealed record FilaSector(Seccion Sector, Dictionary<int, int> PorAsignacion, int SinAsignar)
    {
        public int Total => PorAsignacion.Values.Sum() + SinAsignar;
    }

    public List<Asignacion> Lista { get; private set; } = [];
    public Dictionary<int, int> Activos { get; private set; } = [];
    public int SinAsignar { get; private set; }
    /// <summary>Inicio del periodo de la configuracion general: el que usa una asignacion sin uno propio.</summary>
    public int InicioGeneral { get; private set; } = 28;
    public List<FilaSector> Sectores { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Lista = await db.Asignaciones.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync();
        InicioGeneral = (await configuracion.ObtenerAsync()).InicioPeriodoLiquidacion;
        var activos = await (await alcance.PermitidosAsync()).Where(e => e.Activo).Select(e => new { e.SeccionId, e.AsignacionId }).ToListAsync();
        Activos = activos.Where(e => e.AsignacionId != null).GroupBy(e => e.AsignacionId!.Value).ToDictionary(g => g.Key, g => g.Count());
        SinAsignar = activos.Count(e => e.AsignacionId == null);
        var secciones = await (await alcance.SeccionesPermitidasAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        Sectores = secciones.Select(s =>
        {
            var del = activos.Where(e => e.SeccionId == s.Id).ToList();
            return new FilaSector(s, del.Where(e => e.AsignacionId != null).GroupBy(e => e.AsignacionId!.Value).ToDictionary(g => g.Key, g => g.Count()),
                del.Count(e => e.AsignacionId == null));
        }).Where(f => f.Total > 0).ToList();
    }

    private IActionResult Volver(string? mensaje = null, string? error = null)
    {
        if (mensaje != null) TempData["Mensaje"] = mensaje;
        if (error != null) TempData["Error"] = error;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostGuardarAsync(int? id, string? nombre, int? inicio)
    {
        var n = nombre?.Trim();
        if (string.IsNullOrEmpty(n) || n.Length > 60) return Volver(error: "Escribí el nombre (hasta 60 letras).");
        if (inicio is < 1 or > 28) return Volver(error: "El período empieza entre el día 1 y el 28 (o vacío: el de la configuración general).");
        if (await db.Asignaciones.AnyAsync(a => a.Id != id && a.Nombre.ToLower() == n.ToLower())) return Volver(error: $"Ya existe la asignación {n}.");
        if (id is int i)
        {
            var a = await db.Asignaciones.FirstOrDefaultAsync(x => x.Id == i);
            if (a == null) return NotFound();
            a.Nombre = n;
            a.InicioPeriodo = inicio;
        }
        else db.Asignaciones.Add(new Asignacion { Nombre = n, InicioPeriodo = inicio });
        await db.SaveChangesAsync();
        return Volver($"Listo: se guardó la asignación {n}" + (inicio is int d
            ? $"; su período de liquidación empieza el día {d}{(d == 1 ? " (mes calendario)" : "")}."
            : "; usa el período de la configuración general."));
    }

    /// <summary>Desactivar: deja de ofrecerse para asignar; quienes la tienen la conservan.</summary>
    public async Task<IActionResult> OnPostActivaAsync(int id, bool activa)
    {
        var a = await db.Asignaciones.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        a.Activa = activa;
        await db.SaveChangesAsync();
        return Volver(activa ? $"Listo: {a.Nombre} se puede volver a asignar." : $"Listo: {a.Nombre} ya no se ofrece para asignar (quienes la tienen la conservan).");
    }

    /// <summary>Asigna a todos los activos que todavia no tienen asignacion.</summary>
    public async Task<IActionResult> OnPostTodosSinAsignarAsync(int asignacion)
    {
        var a = await db.Asignaciones.FirstOrDefaultAsync(x => x.Id == asignacion && x.Activa);
        if (a == null) return Volver(error: "Elegí la asignación.");
        var ids = await (await alcance.PermitidosAsync()).Where(e => e.Activo && e.AsignacionId == null).Select(e => e.Id).ToListAsync();
        int n = await db.Empleados.Where(e => ids.Contains(e.Id))
            .ExecuteUpdateAsync(x => x.SetProperty(e => e.AsignacionId, a.Id).SetProperty(e => e.ActualizadoEn, DateTime.UtcNow));
        await traslados.CorregirAsync(ids, a.Id);
        await db.SaveChangesAsync();
        await auditoria.RegistrarAsync(AccionesAuditoria.Modificacion, $"Asignación masiva: {n} sin asignar a {a.Nombre}.", "empleados", cambios: new { AsignacionId = a.Id, Empleados = ids });
        return Volver($"Listo: {(n == 1 ? "1 persona" : $"{n} personas")} en {a.Nombre}.");
    }

    /// <summary>Asigna a todos los activos de un sector; con soloSinAsignar, no cambia a quien ya tiene una.</summary>
    public async Task<IActionResult> OnPostPorSectorAsync(int sector, int asignacion, bool soloSinAsignar)
    {
        var a = await db.Asignaciones.FirstOrDefaultAsync(x => x.Id == asignacion && x.Activa);
        if (a == null) return Volver(error: "Elegí la asignación.");
        var q = (await alcance.PermitidosAsync()).Where(e => e.Activo && e.SeccionId == sector);
        if (soloSinAsignar) q = q.Where(e => e.AsignacionId == null);
        var ids = await q.Select(e => e.Id).ToListAsync();
        int n = await db.Empleados.Where(e => ids.Contains(e.Id))
            .ExecuteUpdateAsync(x => x.SetProperty(e => e.AsignacionId, a.Id).SetProperty(e => e.ActualizadoEn, DateTime.UtcNow));
        await traslados.CorregirAsync(ids, a.Id);
        await db.SaveChangesAsync();
        var nombre = await db.Secciones.Where(s => s.Id == sector).Select(s => s.Descripcion).FirstOrDefaultAsync();
        await auditoria.RegistrarAsync(AccionesAuditoria.Modificacion, $"Asignación masiva: {n} de {nombre} a {a.Nombre}.", "empleados", cambios: new { AsignacionId = a.Id, Empleados = ids });
        return Volver($"Listo: {(n == 1 ? "1 persona" : $"{n} personas")} de {nombre} en {a.Nombre}.");
    }
}
