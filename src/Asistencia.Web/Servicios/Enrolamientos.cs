using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Relojes donde cada persona tiene que fichar y si ya esta enrolada en cada uno. Un pedido pendiente se da por
/// cumplido solo cuando llega la primera fichada de esa persona en ese reloj (desde el dia del pedido).
/// </summary>
public sealed class Enrolamientos(AsistenciaContext db)
{
    /// <summary>Confirma los pendientes que ya ficharon. Si se pasa un empleado, solo los de esa persona.</summary>
    public async Task ConfirmarConFichadasAsync(int? empleadoId = null)
    {
        var pendientes = await db.EmpleadoRelojes.Where(x => x.EnroladoEn == null && (empleadoId == null || x.EmpleadoId == empleadoId))
            .ToListAsync();
        if (pendientes.Count == 0) return;
        var ids = pendientes.Select(p => p.EmpleadoId).Distinct().ToList();
        var relojes = pendientes.Select(p => p.RelojId).Distinct().ToList();
        var fichadas = await db.FichadasEfectivas.AsNoTracking()
            .Where(f => ids.Contains(f.EmpleadoId) && f.RelojId != null && relojes.Contains(f.RelojId.Value))
            .Select(f => new { f.EmpleadoId, RelojId = f.RelojId!.Value, f.FechaHora })
            .ToListAsync();
        foreach (var p in pendientes)
        {
            var suyas = fichadas.Where(f => f.EmpleadoId == p.EmpleadoId && f.RelojId == p.RelojId).Select(f => f.FechaHora).ToList();
            if (suyas.Count == 0) continue;
            // La primera desde el pedido; si ya fichaba ahi de antes (una persona que cambia de reloj), ya estaba enrolado.
            p.EnroladoEn = suyas.Where(f => f >= p.PedidoEn.Date).DefaultIfEmpty(suyas.Max()).Min();
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Pide copiar a los relojes pendientes de la orden lo que Asis tiene de la persona (cara, huellas, tarjeta, clave), para
    /// que el Conector lo escriba en el proximo minuto. Lo mismo hace el Conector cada 10 minutos; aca es para no esperar.
    /// Solo en relojes con la lista de enrolados bien leida (para saber que tiene ya).
    /// </summary>
    public async Task PedirCopiasAsync(int empleadoId, string? usuario)
    {
        var e = await db.Empleados.AsNoTracking().FirstOrDefaultAsync(x => x.Id == empleadoId && x.Activo);
        if (e == null) return;
        var enAsis = (await db.PlantillasBiometricas.Where(p => p.EmpleadoId == empleadoId && p.Datos.Length > 0).Select(p => new { p.Tipo, p.Indice }).ToListAsync())
            .Select(p => PlanCopias.Respaldo(p.Tipo, p.Indice)).OfType<int>().ToHashSet();
        if (enAsis.Count == 0) return;
        var ordenes = await db.EmpleadoRelojes.Include(x => x.Reloj)
            .Where(x => x.EmpleadoId == empleadoId && x.EnroladoEn == null && x.Reloj!.Activo && x.Reloj.DescargaDirecta && x.Reloj.Tipo == TipoReloj.Hf19n)
            .ToListAsync();
        foreach (var o in ordenes.Where(o => !o.Reloj!.ListaRechazada && o.Reloj.UsuariosResultado?.EndsWith("personas enroladas.") == true))
        {
            var fila = await db.RelojEnrolados.AsNoTracking().FirstOrDefaultAsync(x => x.RelojId == o.RelojId && x.NumeroReloj == e.NumeroReloj);
            var pedidas = (await db.RelojCopias.Where(c => c.EmpleadoId == empleadoId && c.RelojId == o.RelojId && !c.Cancelado).Select(c => c.Respaldo).ToListAsync()).ToHashSet();
            foreach (var r in PlanCopias.AEscribir(e.NumeroReloj, PlanCopias.Respaldos(fila?.Respaldos), enAsis, pedidas, fila?.Administrador == true))
                db.RelojCopias.Add(new RelojCopia
                {
                    RelojId = o.RelojId, EmpleadoId = empleadoId, NumeroReloj = e.NumeroReloj, Respaldo = r, Motivo = MotivoCopia.Enrolamiento,
                    PedidoEn = DateTime.Now, PedidoPor = usuario,
                });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Numero de reloj libre para un alta: el siguiente al mayor del padron que nunca haya fichado en ningun reloj
    /// (los numeros de personas borradas siguen apareciendo en el historial).
    /// </summary>
    public async Task<int> NumeroSugeridoAsync()
    {
        int n = (await db.Empleados.MaxAsync(e => (int?)e.NumeroReloj) ?? 0) + 1;
        while (await NumeroUsadoAsync(n) != null) n++;
        return n;
    }

    /// <summary>Por que no se puede usar el numero (o null si esta libre).</summary>
    public async Task<string?> NumeroUsadoAsync(int numero)
    {
        var e = await db.Empleados.AsNoTracking().FirstOrDefaultAsync(x => x.NumeroReloj == numero);
        if (e != null) return $"El número {numero} ya es de {e.Apellido}, {e.Nombre}{(e.Activo ? "" : " (dado de baja)")}.";
        if (await db.FichadasOriginales.AnyAsync(f => f.UsuarioIdRaw == numero) || await db.FichadasCronos.AnyAsync(f => f.NumeroReloj == numero))
            return $"El número {numero} ya tiene fichadas de otra persona (borrada del padrón). Usá otro para no mezclarlas.";
        return null;
    }

    /// <summary>Relojes que mas usa cada sector (ultimos 60 dias), para sugerirlos en el alta.</summary>
    public async Task<Dictionary<int, List<int>>> RelojesPorSectorAsync()
    {
        var desde = DateTime.Today.AddDays(-60);
        var usos = await db.FichadasEfectivas.AsNoTracking()
            .Where(f => f.FechaHora >= desde && f.RelojId != null)
            .Join(db.Empleados.Where(e => e.SeccionId != null), f => f.EmpleadoId, e => e.Id, (f, e) => new { Seccion = e.SeccionId!.Value, Reloj = f.RelojId!.Value })
            .GroupBy(x => new { x.Seccion, x.Reloj })
            .Select(g => new { g.Key.Seccion, g.Key.Reloj, Cantidad = g.Count() })
            .ToListAsync();
        // Un reloj se sugiere si junta al menos el 20 % de las fichadas del sector.
        return usos.GroupBy(u => u.Seccion).ToDictionary(g => g.Key, g =>
        {
            int total = g.Sum(x => x.Cantidad);
            return g.Where(x => x.Cantidad * 5 >= total).OrderByDescending(x => x.Cantidad).Select(x => x.Reloj).ToList();
        });
    }
}
