using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Sucursales que se van habilitando para fichar en Asis: cada sector tiene su horario habitual y, desde una fecha, su gente
/// deja de ser "No ficha", pasa a usar el legajo como numero de reloj (es el usuario de CrossChex) y toma ese horario.
/// Las altas posteriores del sector entran asi directamente.
/// </summary>
public sealed class FichaPorSector(AsistenciaContext db, Alcance alcance)
{
    public sealed record Resultado(int Habilitados, int HorariosAsignados, int SinLegajo, int NumeroOcupado);

    /// <summary>Guarda el horario habitual del sector y, si <paramref name="desde"/> tiene fecha, habilita a toda su gente activa.</summary>
    public async Task<Resultado?> GuardarAsync(int seccionId, int? horarioId, bool sabadoIngles, DateOnly? desde)
    {
        var s = await db.Secciones.FirstOrDefaultAsync(x => x.Id == seccionId);
        if (s == null) return null;
        s.HorarioId = horarioId;
        s.SabadoIngles = sabadoIngles;
        if (desde == null || horarioId == null) { await db.SaveChangesAsync(); return new(0, 0, 0, 0); }
        s.FichaDesde = desde;

        var ahora = DateTime.UtcNow;
        var empleados = await db.Empleados.Where(e => e.SeccionId == seccionId && e.Activo).ToListAsync();
        var ids = empleados.Select(e => e.Id).ToList();
        var vigentes = await db.EmpleadoHorarios.Where(x => ids.Contains(x.EmpleadoId) && x.VigenteHasta == null).ToListAsync();
        var usados = (await db.Empleados.Where(e => !ids.Contains(e.Id)).Select(e => e.NumeroReloj).ToListAsync()).ToHashSet();
        int habilitados = 0, horarios = 0, sinLegajo = 0, ocupado = 0;
        foreach (var e in empleados)
        {
            if (e.NoFicha)
            {
                if (!int.TryParse(e.Legajo, out var legajo) || legajo <= 0) { sinLegajo++; continue; }
                if (usados.Contains(legajo)) { ocupado++; continue; }
                e.NoFicha = false;
                e.NumeroReloj = legajo;
                habilitados++;
            }
            usados.Add(e.NumeroReloj);
            e.SabadoIngles = sabadoIngles;
            e.ActualizadoEn = ahora;
            if (AsignarHorario(e, vigentes.FirstOrDefault(v => v.EmpleadoId == e.Id), horarioId.Value, Max(desde.Value, e.FechaIngreso), ahora)) horarios++;
        }
        await db.SaveChangesAsync();
        return new(habilitados, horarios, sinLegajo, ocupado);
    }

    /// <summary>
    /// Alta nueva en un sector ya habilitado: entra fichando con el horario del sector (si tiene legajo y el numero esta libre).
    /// Devuelve false si queda como "No ficha".
    /// </summary>
    public static bool PrepararAlta(AsistenciaContext db, Empleado e, Seccion s, string usuario, DateTime ahora, ISet<int> numerosUsados)
    {
        if (s.FichaDesde == null || s.HorarioId == null) return false;
        if (!int.TryParse(e.Legajo, out var legajo) || legajo <= 0 || numerosUsados.Contains(legajo)) return false;
        numerosUsados.Remove(e.NumeroReloj);
        e.NoFicha = false;
        e.NumeroReloj = legajo;
        e.SabadoIngles = s.SabadoIngles;
        numerosUsados.Add(legajo);
        db.EmpleadoHorarios.Add(new EmpleadoHorario
        {
            Empleado = e, HorarioId = s.HorarioId.Value, VigenteDesde = Max(s.FichaDesde.Value, e.FechaIngreso),
            Usuario = usuario, CreadoEn = ahora, Observacion = "Horario de su sucursal",
        });
        return true;
    }

    /// <summary>Cierra el horario vigente el dia anterior y abre el nuevo; si ya tiene ese horario, no hace nada.</summary>
    private bool AsignarHorario(Empleado e, EmpleadoHorario? vigente, int horarioId, DateOnly desde, DateTime ahora)
    {
        if (vigente?.HorarioId == horarioId) return false;
        if (vigente != null)
        {
            if (vigente.VigenteDesde >= desde) { vigente.HorarioId = horarioId; vigente.Usuario = alcance.NombreUsuario; vigente.Observacion = "Horario de su sucursal"; return true; }
            vigente.VigenteHasta = desde.AddDays(-1);
        }
        db.EmpleadoHorarios.Add(new EmpleadoHorario
        {
            EmpleadoId = e.Id, HorarioId = horarioId, VigenteDesde = desde, Usuario = alcance.NombreUsuario, CreadoEn = ahora,
            Observacion = "Horario de su sucursal",
        });
        return true;
    }

    private static DateOnly Max(DateOnly a, DateOnly? b) => b is DateOnly x && x > a ? x : a;
}
