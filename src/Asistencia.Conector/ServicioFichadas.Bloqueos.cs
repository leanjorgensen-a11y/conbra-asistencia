using System.Globalization;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Lista de enrolados de cada reloj y bloqueo de quien no debe fichar.
/// Una vez por dia, de madrugada, se lee la lista de usuarios de cada HF19N (el reloj no acepta fichadas durante un
/// segundo) y se guarda en reloj_enrolados; tambien enseguida si nunca se leyo o se pidio desde el panel (UsuariosLeidosEn null).
/// Se le inhabilitan todas sus credenciales a quien sigue enrolado y: esta de baja (si el bloqueo por baja esta activado:
/// Configuracion > Relojes > Bloqueo por baja), esta en los dias de una suspension (sancion no anulada), o tiene un
/// bloqueo vigente cargado en su ficha. Cuando se reactiva o termina la suspension o el bloqueo, se le vuelven a habilitar.
/// Probado el 19/10/2026 en Administracion: el reloj rechaza la credencial inhabilitada y sigue aceptando las otras.
/// </summary>
public sealed partial class ServicioFichadas
{
    public const string ParametroBloqueo = nameof(ValoresConfiguracion.BloqueoPorBaja);
    private static bool TocaListaUsuarios(Reloj r, DateTime ahora) =>
        r.UsuariosLeidosEn is not DateTime l
        || ahora - l >= TimeSpan.FromHours(20) && ahora.Hour is >= 2 and < 5
        || ahora - l >= TimeSpan.FromHours(48); // el conector estuvo parado de madrugada
    private static readonly TimeSpan CadaBloqueos = TimeSpan.FromMinutes(10);
    /// <summary>Tope de personas por reloj en cada turno (el resto queda para el siguiente).</summary>
    private const int MaxPedidos = 200;
    private const int MaxBorrados = 100;

    private async Task UsuariosYBloqueosAsync(AsistenciaContext db, CancellationToken ct)
    {
        var ahora = DateTime.Now;
        var relojes = await db.Relojes.Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n).ToListAsync(ct);
        foreach (var reloj in relojes.Where(r => TocaListaUsuarios(r, ahora)))
        {
            ct.ThrowIfCancellationRequested();
            await LeerUsuariosAsync(db, reloj, ct);
        }

        ahora = DateTime.Now;
        var aRevisar = relojes.Where(r => r.UsuariosLeidosEn != null && (r.BloqueosEn == null || ahora - r.BloqueosEn >= CadaBloqueos)).ToList();
        if (aRevisar.Count == 0) return;
        bool porBaja = await db.Parametros.AnyAsync(p => p.Clave == ParametroBloqueo && p.Valor == "S", ct);
        var sanciones = await SancionadosAsync(db, DateOnly.FromDateTime(ahora), ct);
        foreach (var reloj in aRevisar)
        {
            ct.ThrowIfCancellationRequested();
            await BloquearAsync(db, reloj, porBaja, sanciones, ct);
        }
    }

    /// <summary>Numero de reloj -> por que esta bloqueado hoy (bloqueo de la ficha o suspension).</summary>
    private static async Task<Dictionary<int, string>> SancionadosAsync(AsistenciaContext db, DateOnly hoy, CancellationToken ct)
    {
        var motivos = await db.EmpleadoBloqueos.Where(b => b.LevantadoEn == null && b.Desde <= hoy && (b.Hasta == null || b.Hasta >= hoy))
            .Select(b => new { b.Empleado!.NumeroReloj, Motivo = "bloqueo: " + b.Motivo }).ToListAsync(ct);
        motivos.AddRange(await db.Sanciones.Where(x => x.AnuladaEn == null && x.Dias > 0 && x.Desde <= hoy && x.Hasta >= hoy)
            .Select(x => new { x.Empleado!.NumeroReloj, Motivo = "suspensión hasta el " + x.Hasta!.Value.ToString("dd/MM") }).ToListAsync(ct));
        return motivos.GroupBy(m => m.NumeroReloj).ToDictionary(g => g.Key, g => g.First().Motivo);
    }

    private async Task LeerUsuariosAsync(AsistenciaContext db, Reloj reloj, CancellationToken ct)
    {
        var l = await EjecutarLectorAsync(reloj, "--usuarios", ct);
        reloj.UsuariosLeidosEn = DateTime.Now;
        var csv = l.Lineas.LastOrDefault(x => x.Contains("  CSV: ")) is string c ? c[(c.IndexOf("  CSV: ") + 7)..].Trim() : null;
        if (!l.Ok || csv == null || !File.Exists(csv))
        {
            reloj.UsuariosResultado = Corto(l.Ok ? "El lector no genero la lista." : l.Resultado);
            log.LogError("{Reloj}: no se pudo leer la lista de usuarios. {Resultado}", reloj.Nombre, reloj.UsuariosResultado);
            await db.SaveChangesAsync(ct);
            return;
        }

        // usuario;emachine;respaldo;privilegio;habilitado
        var respaldos = new Dictionary<int, SortedSet<int>>();
        var administradores = new HashSet<int>();
        foreach (var linea in File.ReadLines(csv).Skip(1))
        {
            var p = linea.Split(';');
            if (p.Length < 3 || !int.TryParse(p[0], CultureInfo.InvariantCulture, out var u) || !int.TryParse(p[2], CultureInfo.InvariantCulture, out var b)) continue;
            if (!respaldos.TryGetValue(u, out var set)) respaldos[u] = set = [];
            set.Add(b);
            if (p.Length >= 4 && int.TryParse(p[3], CultureInfo.InvariantCulture, out var priv) && priv != 0) administradores.Add(u);
        }
        // Lista casi vacia comparada con la anterior: lo borraron o lo cambiaron. No se guarda, para no perder quien estaba
        // (con eso se restaura). Se resuelve desde el panel: restaurar desde Asis o aceptar la lista nueva.
        int anterior = await db.RelojEnrolados.CountAsync(x => x.RelojId == reloj.Id, ct);
        if (!reloj.ListaNuevaAceptada && PlanCopias.ListaSospechosa(anterior, respaldos.Count))
        {
            reloj.ListaRechazada = true;
            reloj.UsuariosResultado = $"La lista vino con {respaldos.Count} personas y antes había {anterior}: no se guardó (¿reloj borrado o cambiado?).";
            await db.SaveChangesAsync(ct);
            File.Delete(csv);
            log.LogError("{Reloj}: {Resultado}", reloj.Nombre, reloj.UsuariosResultado);
            return;
        }
        reloj.ListaRechazada = false;
        reloj.ListaNuevaAceptada = false;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.RelojEnrolados.Where(x => x.RelojId == reloj.Id).ExecuteDeleteAsync(ct);
            var leido = reloj.UsuariosLeidosEn.Value;
            db.RelojEnrolados.AddRange(respaldos.Select(kv => new RelojEnrolado
                { RelojId = reloj.Id, NumeroReloj = kv.Key, Respaldos = string.Join(",", kv.Value), Administrador = administradores.Contains(kv.Key), LeidoEn = leido }));
            reloj.UsuariosResultado = $"{respaldos.Count} personas enroladas.";
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        File.Delete(csv);
        log.LogInformation("{Reloj}: {Resultado}", reloj.Nombre, reloj.UsuariosResultado);
    }

    private async Task BloquearAsync(AsistenciaContext db, Reloj reloj, bool porBaja, Dictionary<int, string> sanciones, CancellationToken ct)
    {
        reloj.BloqueosEn = DateTime.Now;
        // Sin una lista leida bien no se sabe quien es administrador: no se toca nada hasta la proxima lectura.
        if (reloj.UsuariosResultado?.EndsWith("personas enroladas.") != true) { await db.SaveChangesAsync(ct); return; }
        var enroladas = await db.RelojEnrolados.Where(x => x.RelojId == reloj.Id).ToListAsync(ct);
        var enrolados = enroladas.Select(x => x.NumeroReloj).ToHashSet();
        var admins = enroladas.Where(x => x.Administrador).Select(x => x.NumeroReloj).ToHashSet();
        var empleados = (await db.Empleados.Select(e => new { e.Id, e.NumeroReloj, e.Activo, e.Apellido, e.Nombre, e.FechaBaja }).ToListAsync(ct))
            .ToDictionary(e => e.NumeroReloj);
        var bloqueos = await db.RelojBloqueos.Where(x => x.RelojId == reloj.Id).ToListAsync(ct);
        var desconocidos = enrolados.Where(n => !empleados.ContainsKey(n) && !admins.Contains(n) && !PlanBloqueos.Protegidos.Contains(n)).ToHashSet();
        var pedidos = PlanBloqueos.Calcular(enrolados,
            porBaja ? empleados.Values.Where(e => !e.Activo).Select(e => e.NumeroReloj).ToHashSet() : [],
            sanciones.Keys.ToHashSet(),
            empleados.Values.Where(e => e.Activo).Select(e => e.NumeroReloj).ToHashSet(),
            bloqueos.Select(b => b.NumeroReloj).ToHashSet(), desconocidos).Take(MaxPedidos).ToList();

        string Texto(int n) => empleados.TryGetValue(n, out var e) ? $"{e.Apellido}, {e.Nombre} ({n})" : $"Número {n} (no es de nadie en Asis)";
        int? Id(int n) => empleados.TryGetValue(n, out var e) ? e.Id : null;
        int bloqueadas = 0, habilitadas = 0, borradas = 0, errores = 0;
        string? falla = null;

        if (pedidos.Count > 0)
        {
            var l = await LectorConArchivoAsync(reloj, "--bloqueos", pedidos.Select(p => $"{p.NumeroReloj};{(p.Habilitar ? 1 : 0)}"), ct);
            // BLOQUEO_RESULTADO: usuario;OK|NO_ENROLADO|ERROR;credenciales;fallidas
            var resultados = Resultados(l, "BLOQUEO_RESULTADO: ");
            if (!l.Ok && resultados.Count == 0) falla = l.Resultado;
            foreach (var p in pedidos)
            {
                var r = resultados.GetValueOrDefault(p.NumeroReloj);
                if (!p.Habilitar && r == "OK")
                {
                    db.RelojBloqueos.Add(new RelojBloqueo { RelojId = reloj.Id, NumeroReloj = p.NumeroReloj, BloqueadoEn = DateTime.Now, Resultado = r });
                    var porque = sanciones.TryGetValue(p.NumeroReloj, out var m) ? m : desconocidos.Contains(p.NumeroReloj) ? "no es de nadie en Asis" : "dada de baja";
                    Auditar(db, Id(p.NumeroReloj), $"{Texto(p.NumeroReloj)}: se inhabilitaron sus credenciales en el reloj {reloj.Nombre} ({porque}).");
                    bloqueadas++;
                }
                else if (!p.Habilitar && r == "NO_ENROLADO")
                    // Ya no estaba en el reloj: se saca de la lista hasta la proxima lectura.
                    db.RelojEnrolados.RemoveRange(enroladas.Where(x => x.NumeroReloj == p.NumeroReloj));
                else if (p.Habilitar && r is "OK" or "NO_ENROLADO")
                {
                    db.RelojBloqueos.Remove(bloqueos.First(b => b.NumeroReloj == p.NumeroReloj));
                    Auditar(db, Id(p.NumeroReloj), $"{Texto(p.NumeroReloj)}: se volvieron a habilitar sus credenciales en el reloj {reloj.Nombre}.");
                    habilitadas++;
                }
                else errores++;
            }
            await db.SaveChangesAsync(ct);
        }

        // A los 90 dias: borrar del reloj las bajas y los numeros desconocidos que siguen bloqueados.
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        var aBorrar = bloqueos.Where(b => db.Entry(b).State != EntityState.Deleted && enrolados.Contains(b.NumeroReloj) && !admins.Contains(b.NumeroReloj))
            .Where(b =>
            {
                empleados.TryGetValue(b.NumeroReloj, out var e);
                return PlanBloqueos.SeBorraEl(new(b.NumeroReloj, b.BloqueadoEn), esBaja: e is { Activo: false }, e?.FechaBaja,
                    esDesconocido: e == null, porBaja) is DateOnly f && f <= hoy;
            })
            .OrderBy(b => b.BloqueadoEn).Take(MaxBorrados).ToList();
        if (aBorrar.Count > 0)
        {
            var l = await LectorConArchivoAsync(reloj, "--borrar-usuarios", aBorrar.Select(b => b.NumeroReloj.ToString(CultureInfo.InvariantCulture)), ct);
            // BORRADO_RESULTADO: usuario;OK|NO_ENROLADO|ADMIN|ERROR;credenciales
            var resultados = Resultados(l, "BORRADO_RESULTADO: ");
            if (!l.Ok && resultados.Count == 0) falla = l.Resultado;
            foreach (var b in aBorrar)
            {
                var r = resultados.GetValueOrDefault(b.NumeroReloj);
                if (r is "OK" or "NO_ENROLADO")
                {
                    db.RelojBloqueos.Remove(b);
                    db.RelojEnrolados.RemoveRange(enroladas.Where(x => x.NumeroReloj == b.NumeroReloj));
                    Auditar(db, Id(b.NumeroReloj), $"{Texto(b.NumeroReloj)}: se borró del reloj {reloj.Nombre} (bloqueada desde el {b.BloqueadoEn:dd/MM/yyyy}).");
                    borradas++;
                }
                else if (r != "ADMIN") errores++;
            }
            await db.SaveChangesAsync(ct);
        }

        if (bloqueadas + habilitadas + borradas + errores == 0 && falla == null) { await db.SaveChangesAsync(ct); return; }
        reloj.BloqueosResultado = Corto(falla ?? $"{bloqueadas} bloqueadas, {habilitadas} habilitadas, {borradas} borradas"
            + (errores > 0 ? $", {errores} con error (se reintenta)." : "."));
        await db.SaveChangesAsync(ct);
        if (errores > 0 || falla != null) log.LogError("{Reloj}: bloqueos en el reloj. {Resultado}", reloj.Nombre, reloj.BloqueosResultado);
        else log.LogInformation("{Reloj}: bloqueos en el reloj. {Resultado}", reloj.Nombre, reloj.BloqueosResultado);
    }

    private async Task<Lectura> LectorConArchivoAsync(Reloj reloj, string modo, IEnumerable<string> lineas, CancellationToken ct)
    {
        Directory.CreateDirectory(op.CarpetaCsv);
        var archivo = Path.Combine(op.CarpetaCsv, $"{modo.TrimStart('-')}_reloj{reloj.Id}.txt");
        await File.WriteAllLinesAsync(archivo, lineas, ct);
        try { return await EjecutarLectorAsync(reloj, modo, ct, archivo); }
        finally { File.Delete(archivo); }
    }

    /// <summary>Lineas "CLAVE: usuario;RESULTADO;..." de la salida del lector: usuario -> resultado (vale la ultima).</summary>
    private static Dictionary<int, string> Resultados(Lectura l, string clave)
    {
        var r = new Dictionary<int, string>();
        foreach (var x in l.Lineas.Where(x => x.Contains(clave)))
        {
            var p = x[(x.IndexOf(clave) + clave.Length)..].Trim().Split(';');
            if (p.Length >= 2 && int.TryParse(p[0], CultureInfo.InvariantCulture, out var n)) r[n] = p[1];
        }
        return r;
    }

    private static void Auditar(AsistenciaContext db, int? empleadoId, string descripcion) =>
        db.Auditoria.Add(new RegistroAuditoria
        {
            Fecha = DateTime.UtcNow,
            Usuario = "Conector",
            Accion = AccionesAuditoria.Modificacion,
            Tabla = empleadoId == null ? "relojes" : "empleados",
            RegistroId = empleadoId?.ToString(CultureInfo.InvariantCulture),
            Descripcion = descripcion.Length > 300 ? descripcion[..300] : descripcion,
        });
}
