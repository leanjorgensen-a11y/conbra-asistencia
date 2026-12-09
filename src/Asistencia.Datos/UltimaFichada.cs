using Microsoft.EntityFrameworkCore;

namespace Asistencia.Datos;

/// <summary>
/// Ultima fichada valida de cada persona, con los mismos criterios que v_fichadas_efectivas (sin las anuladas, sin los
/// duplicados de Cronos, con las agregadas a mano, y solo de relojes de la asignacion en que estaba ese dia) pero buscando la ultima de cada origen por indice: la vista agrupada
/// recorre todas las fichadas (2 s con 680.000); esto tarda ~0,1 s. Probado: da lo mismo para todas las personas.
/// </summary>
public static class UltimaFichada
{
    private sealed record Fila(int Id, DateTime? Ultima);

    public static async Task<Dictionary<int, DateTime>> UltimasFichadasAsync(this AsistenciaContext db, IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0) return [];
        var filas = await db.Database.SqlQueryRaw<Fila>("""
            SELECT e.id AS "Id", greatest(r.f, c.f, a.f) AS "Ultima"
            FROM empleados e
            LEFT JOIN LATERAL (SELECT f.fecha_hora AS f FROM fichadas_originales f
                WHERE f.usuario_id_raw = e.numero_reloj
                  AND (NOT EXISTS (SELECT 1 FROM relojes rl WHERE rl.id = f.reloj_id AND rl.asignacion_id IS NOT NULL)
                       OR NOT EXISTS (SELECT 1 FROM empleado_asignaciones ea WHERE ea.empleado_id = e.id)
                       OR EXISTS (SELECT 1 FROM empleado_asignaciones ea JOIN relojes rl ON rl.id = f.reloj_id
                                  WHERE ea.empleado_id = e.id AND ea.asignacion_id = rl.asignacion_id
                                    AND f.fecha_hora::date >= ea.desde AND (ea.hasta IS NULL OR f.fecha_hora::date <= ea.hasta)))
                  AND NOT EXISTS (SELECT 1 FROM fichadas_ajustes b WHERE b.tipo = 'BAJA' AND b.anulado_en IS NULL AND b.origen = 'RELOJ' AND b.origen_id = f.id)
                ORDER BY f.fecha_hora DESC LIMIT 1) r ON true
            LEFT JOIN LATERAL (SELECT c.fecha_hora AS f FROM fichadas_cronos c
                WHERE c.numero_reloj = e.numero_reloj AND NOT c.borrada_en_cronos
                  AND (NOT EXISTS (SELECT 1 FROM relojes rl WHERE rl.id = c.reloj_id AND rl.asignacion_id IS NOT NULL)
                       OR NOT EXISTS (SELECT 1 FROM empleado_asignaciones ea WHERE ea.empleado_id = e.id)
                       OR EXISTS (SELECT 1 FROM empleado_asignaciones ea JOIN relojes rl ON rl.id = c.reloj_id
                                  WHERE ea.empleado_id = e.id AND ea.asignacion_id = rl.asignacion_id
                                    AND c.fecha_hora::date >= ea.desde AND (ea.hasta IS NULL OR c.fecha_hora::date <= ea.hasta)))
                  AND NOT EXISTS (SELECT 1 FROM fichadas_originales o WHERE o.reloj_id = c.reloj_id AND o.usuario_id_raw = c.numero_reloj
                                  AND o.fecha_hora >= c.fecha_hora AND o.fecha_hora < c.fecha_hora + interval '1 minute')
                  AND NOT EXISTS (SELECT 1 FROM fichadas_ajustes b WHERE b.tipo = 'BAJA' AND b.anulado_en IS NULL AND b.origen = 'CRONOS' AND b.origen_id = c.cronos_id)
                ORDER BY c.fecha_hora DESC LIMIT 1) c ON true
            LEFT JOIN LATERAL (SELECT max(a.fecha_hora) AS f FROM fichadas_ajustes a
                WHERE a.empleado_id = e.id AND a.tipo = 'ALTA' AND a.anulado_en IS NULL
                  AND NOT EXISTS (SELECT 1 FROM fichadas_ajustes b WHERE b.tipo = 'BAJA' AND b.anulado_en IS NULL AND b.origen = 'AJUSTE' AND b.origen_id = a.id)) a ON true
            WHERE e.id = ANY({0})
            """, ids.ToArray()).ToListAsync();
        return filas.Where(f => f.Ultima != null).ToDictionary(f => f.Id, f => f.Ultima!.Value);
    }
}
