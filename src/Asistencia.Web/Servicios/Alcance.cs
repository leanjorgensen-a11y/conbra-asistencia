using System.Security.Claims;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Que empleados puede ver el usuario actual. Administrador ve a todos; RRHH, a los de sus asignaciones (Central,
/// Sucursales...; sin ninguna marcada, a todos); Encargado y Consulta, solo los de sus secciones asignadas. Toda pagina que
/// liste empleados pasa por aca.
/// Ademas, lo que se muestra pasa por el filtro global de asignacion (Central, Sucursales o todas),
/// que cada uno elige arriba en el menu: <see cref="EmpleadosAsync"/> lo aplica; <see cref="PermitidosAsync"/>
/// no (es para permisos: abrir una ficha, dar de baja, importar).
/// </summary>
public sealed class Alcance(AsistenciaContext db, UserManager<Usuario> usuarios, IHttpContextAccessor http)
{
    /// <summary>Cookie con el filtro global: el id de la asignacion, o "todas".</summary>
    public const string CookieFiltro = "asignacion";
    public const string Todas = "todas";

    /// <summary>
    /// VeTodo: todos los sectores (Administrador y RRHH). Asignaciones: a cuales se limita (RRHH con asignaciones marcadas);
    /// null = todas.
    /// </summary>
    private (bool VeTodo, HashSet<int> Secciones, HashSet<int>? Asignaciones)? cache;
    private (int? Id, string Nombre)? filtro;
    private List<Asignacion>? permitidas;

    private async Task<(bool VeTodo, HashSet<int> Secciones, HashSet<int>? Asignaciones)> CargarAsync()
    {
        if (cache != null) return cache.Value;
        var principal = http.HttpContext?.User ?? new ClaimsPrincipal();
        var id = usuarios.GetUserId(principal);
        if (id == null) return (cache = (false, [], null)).Value;
        if (principal.IsInRole(Perfiles.Administrador)) return (cache = (true, [], null)).Value;
        if (principal.IsInRole(Perfiles.Rrhh))
        {
            var asignaciones = await db.Users.Where(u => u.Id == id).SelectMany(u => u.Asignaciones.Select(a => a.Id)).ToListAsync();
            return (cache = (true, [], asignaciones.Count == 0 ? null : asignaciones.ToHashSet())).Value;
        }
        var secciones = await db.Users.Where(u => u.Id == id)
            .SelectMany(u => u.Secciones.Select(s => s.Id)).ToListAsync();
        return (cache = (false, secciones.ToHashSet(), null)).Value;
    }

    /// <summary>Asignaciones activas que puede ver: para el filtro de arriba y para elegir a cual pertenece una persona.</summary>
    public async Task<List<Asignacion>> AsignacionesPermitidasAsync()
    {
        if (permitidas != null) return permitidas;
        var (_, _, asignaciones) = await CargarAsync();
        var activas = await db.Asignaciones.AsNoTracking().Where(a => a.Activa).OrderBy(a => a.Id).ToListAsync();
        return permitidas = asignaciones == null ? activas : activas.Where(a => asignaciones.Contains(a.Id)).ToList();
    }

    /// <summary>Si puede asignar a alguien a esa asignacion (o dejarlo sin asignacion: solo quien ve todas).</summary>
    public async Task<bool> PuedeAsignarAAsync(int? asignacionId)
    {
        var (_, _, asignaciones) = await CargarAsync();
        return asignaciones == null || (asignacionId is int a && asignaciones.Contains(a));
    }

    /// <summary>
    /// El filtro global elegido: la asignacion (Id) o todas (Id null). Sin elegir, Central: es lo que siempre mostro el
    /// sistema. Si la asignacion elegida ya no esta activa, vuelve a Central.
    /// </summary>
    public async Task<(int? Id, string Nombre)> FiltroAsync()
    {
        if (filtro != null) return filtro.Value;
        var activas = await AsignacionesPermitidasAsync();
        var valor = http.HttpContext?.Request.Cookies[CookieFiltro];
        // Con una sola asignacion permitida no hay "Todas": siempre esa.
        if ((valor == Todas && activas.Count != 1) || activas.Count == 0) return (filtro = (null, "Todas")).Value;
        var elegida = int.TryParse(valor, out var id) ? activas.FirstOrDefault(a => a.Id == id) : null;
        elegida ??= activas.FirstOrDefault(a => a.Nombre.Trim().StartsWith("Central", StringComparison.OrdinalIgnoreCase)) ?? activas[0];
        return (filtro = (elegida.Id, elegida.Nombre)).Value;
    }

    /// <summary>Los que puede ver, sin el filtro global: para permisos y para buscar a alguien puntual.</summary>
    public async Task<IQueryable<Empleado>> PermitidosAsync()
    {
        var (veTodo, secciones, asignaciones) = await CargarAsync();
        var q = db.Empleados.AsNoTracking();
        if (asignaciones != null) q = q.Where(e => e.AsignacionId != null && asignaciones.Contains(e.AsignacionId.Value));
        return veTodo ? q : q.Where(e => e.SeccionId != null && secciones.Contains(e.SeccionId.Value));
    }

    /// <summary>Los que se muestran: los que puede ver, dentro del filtro global (Central, Sucursales...).</summary>
    public async Task<IQueryable<Empleado>> EmpleadosAsync()
    {
        var q = await PermitidosAsync();
        var (asignacion, _) = await FiltroAsync();
        return asignacion is int id ? q.Where(e => e.AsignacionId == id) : q;
    }

    /// <summary>Sectores que puede ver, sin el filtro global (configuracion).</summary>
    public async Task<IQueryable<Seccion>> SeccionesPermitidasAsync()
    {
        var (veTodo, secciones, asignaciones) = await CargarAsync();
        var q = db.Secciones.AsNoTracking().Where(s => !s.EsBaja);
        if (asignaciones != null) q = q.Where(s => s.AsignacionId == null || asignaciones.Contains(s.AsignacionId.Value));
        return veTodo ? q : q.Where(s => secciones.Contains(s.Id));
    }

    /// <summary>Sectores para elegir en los filtros: los de la asignacion del filtro global (y los que no tienen una).</summary>
    public async Task<IQueryable<Seccion>> SeccionesAsync()
    {
        var q = await SeccionesPermitidasAsync();
        var (asignacion, _) = await FiltroAsync();
        return asignacion is int id ? q.Where(s => s.AsignacionId == id || s.AsignacionId == null) : q;
    }

    /// <summary>Horarios para elegir: los de esa asignacion y los que no tienen una. Sin asignacion (null), los del filtro global.</summary>
    public async Task<List<Horario>> HorariosAsync(int? asignacionId = null, bool usarFiltro = true)
    {
        if (asignacionId == null && usarFiltro) asignacionId = (await FiltroAsync()).Id;
        return await db.Horarios.AsNoTracking().Where(h => h.Activo && (asignacionId == null || h.AsignacionId == null || h.AsignacionId == asignacionId))
            .OrderBy(h => h.Descripcion).ToListAsync();
    }

    public async Task<bool> PuedeVerAsync(int empleadoId) =>
        await (await PermitidosAsync()).AnyAsync(e => e.Id == empleadoId);

    public string NombreUsuario => http.HttpContext?.User.Identity?.Name ?? "desconocido";
}
