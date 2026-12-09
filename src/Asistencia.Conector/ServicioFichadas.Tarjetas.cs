using System.Globalization;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Graba en los relojes las tarjetas pedidas desde la ficha (reloj_tarjetas): alta, cambio o quitar. Si la persona no esta en
/// el reloj, se la crea con la tarjeta. Si esta bloqueada en ese reloj, la tarjeta nueva queda inhabilitada.
/// Probado el 19/10/2026 en el reloj de prueba: la tarjeta vieja deja de fichar y la nueva ficha con el mismo numero.
/// </summary>
public sealed partial class ServicioFichadas
{
    private static readonly TimeSpan ReintentoTarjetas = TimeSpan.FromMinutes(10);

    private async Task TarjetasAsync(AsistenciaContext db, CancellationToken ct)
    {
        var limite = DateTime.Now - ReintentoTarjetas;
        var pendientes = await db.RelojTarjetas.Include(x => x.Reloj).Include(x => x.Empleado)
            .Where(x => x.GrabadaEn == null && !x.Cancelado && (x.IntentoEn == null || x.IntentoEn < limite)
                && x.Reloj!.Activo && x.Reloj.DescargaDirecta && x.Reloj.Tipo == TipoReloj.Hf19n)
            .OrderBy(x => x.PedidoEn).ToListAsync(ct);
        foreach (var grupo in pendientes.GroupBy(x => x.RelojId))
        {
            ct.ThrowIfCancellationRequested();
            var reloj = grupo.First().Reloj!;
            // Uno por persona: si hubiera dos pendientes, vale el ultimo.
            var pedidos = grupo.GroupBy(x => x.NumeroReloj).Select(g => g.Last()).Take(500).ToList();
            var bloqueados = (await db.RelojBloqueos.Where(b => b.RelojId == reloj.Id).Select(b => b.NumeroReloj).ToListAsync(ct)).ToHashSet();

            Directory.CreateDirectory(op.CarpetaCsv);
            var archivo = Path.Combine(op.CarpetaCsv, $"tarjetas_reloj{reloj.Id}.txt");
            await File.WriteAllLinesAsync(archivo, pedidos.Select(p => $"{p.NumeroReloj};{p.Tarjeta};{(bloqueados.Contains(p.NumeroReloj) ? 0 : 1)}"), ct);
            Lectura l;
            try { l = await EjecutarLectorAsync(reloj, "--tarjetas", ct, archivo); }
            finally { File.Delete(archivo); }

            // TARJETA_RESULTADO: usuario;OK|ERROR;anterior. Si una persona aparece dos veces, vale la ultima linea.
            var resultados = new Dictionary<int, (bool Ok, long Anterior)>();
            foreach (var x in l.Lineas.Where(x => x.Contains("TARJETA_RESULTADO: ")))
            {
                var p = x[(x.IndexOf("TARJETA_RESULTADO: ") + 19)..].Trim().Split(';');
                if (p.Length >= 3 && int.TryParse(p[0], CultureInfo.InvariantCulture, out var n) && long.TryParse(p[2], CultureInfo.InvariantCulture, out var ant))
                    resultados[n] = resultados.TryGetValue(n, out var r) ? (r.Ok && p[1] == "OK", r.Anterior) : (p[1] == "OK", ant);
            }
            var ahora = DateTime.Now;
            int ok = 0, mal = 0;
            foreach (var p in pedidos)
            {
                p.IntentoEn = ahora;
                if (resultados.TryGetValue(p.NumeroReloj, out var r) && r.Ok)
                {
                    p.GrabadaEn = ahora; p.Anterior = r.Anterior; ok++;
                    p.Resultado = p.Tarjeta == 0 ? "Tarjeta quitada." : r.Anterior == 0 ? "Tarjeta grabada." : $"Tarjeta cambiada (antes {r.Anterior}).";
                    if (bloqueados.Contains(p.NumeroReloj) && p.Tarjeta != 0) p.Resultado += " Queda inhabilitada: la persona está bloqueada.";
                    await ActualizarEnroladoAsync(db, reloj.Id, p.NumeroReloj, p.Tarjeta != 0, ct);
                    var e = p.Empleado!;
                    db.Auditoria.Add(new RegistroAuditoria
                    {
                        Fecha = DateTime.UtcNow, Usuario = "Conector", Accion = AccionesAuditoria.Modificacion, Tabla = "empleados",
                        RegistroId = e.Id.ToString(CultureInfo.InvariantCulture),
                        Descripcion = $"{e.Apellido}, {e.Nombre} ({e.NumeroReloj}): " + (p.Tarjeta == 0 ? "se le quitó la tarjeta" : $"tarjeta {p.Tarjeta} grabada")
                            + $" en el reloj {reloj.Nombre}" + (r.Anterior != 0 && p.Tarjeta != 0 ? $" (reemplaza a la {r.Anterior})." : ".") + $" Pedido por {p.PedidoPor}.",
                    });
                }
                else { p.Resultado = Corto(l.Ok ? "El reloj no aceptó la tarjeta; se reintenta en 10 minutos." : l.Resultado + " Se reintenta en 10 minutos."); mal++; }
            }
            await db.SaveChangesAsync(ct);
            if (mal > 0) log.LogError("{Reloj}: tarjetas: {Ok} grabadas, {Mal} con error.", reloj.Nombre, ok, mal);
            else log.LogInformation("{Reloj}: tarjetas: {Ok} grabadas.", reloj.Nombre, ok);
        }
    }

    /// <summary>Refleja en la lista de enrolados (hasta la proxima lectura) que el numero tiene o ya no tiene tarjeta.</summary>
    private static async Task ActualizarEnroladoAsync(AsistenciaContext db, int relojId, int numero, bool tieneTarjeta, CancellationToken ct)
    {
        var fila = await db.RelojEnrolados.FirstOrDefaultAsync(x => x.RelojId == relojId && x.NumeroReloj == numero, ct);
        var respaldos = (fila?.Respaldos ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
        if (tieneTarjeta) respaldos.Add(11); else respaldos.Remove(11);
        if (fila == null && respaldos.Count > 0)
            db.RelojEnrolados.Add(new RelojEnrolado { RelojId = relojId, NumeroReloj = numero, Respaldos = "11", LeidoEn = DateTime.Now });
        else if (fila != null && respaldos.Count == 0) db.RelojEnrolados.Remove(fila);
        else if (fila != null) fila.Respaldos = string.Join(",", respaldos.Order());
    }
}
