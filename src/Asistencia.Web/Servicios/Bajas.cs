using Asistencia.Datos;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Bajas y reactivaciones de empleados desde el panel. Mandan sobre Cronos: la sincronizacion
/// ya no cambia el estado de esa persona (Empleado.ActivoDesdePanel).
/// </summary>
public sealed class Bajas(AsistenciaContext db, Alcance alcance)
{
    /// <summary>Da de baja a los empleados (solo los que el usuario puede ver). Devuelve cuantos cambiaron.</summary>
    public async Task<int> DarDeBajaAsync(IReadOnlyCollection<int> ids, DateOnly fecha, string motivo)
    {
        var visibles = await (await alcance.PermitidosAsync()).Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToListAsync();
        var empleados = await db.Empleados.Where(e => visibles.Contains(e.Id) && e.Activo).ToListAsync();
        foreach (var e in empleados)
        {
            e.Activo = false;
            e.ActivoDesdePanel = false;
            e.FechaBaja = fecha;
            e.MotivoBaja = motivo;
            e.EstadoCambiadoPor = alcance.NombreUsuario;
            e.EstadoCambiadoEn = DateTime.UtcNow;
            e.ActualizadoEn = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        return empleados.Count;
    }

    public async Task<bool> ReactivarAsync(int id)
    {
        if (!await alcance.PuedeVerAsync(id)) return false;
        var e = await db.Empleados.FirstAsync(x => x.Id == id);
        e.Activo = true;
        e.ActivoDesdePanel = true;
        e.FechaBaja = null;
        e.MotivoBaja = null;
        e.EstadoCambiadoPor = alcance.NombreUsuario;
        e.EstadoCambiadoEn = DateTime.UtcNow;
        e.ActualizadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return true;
    }
}
