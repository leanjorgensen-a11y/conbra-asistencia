using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Copia de las credenciales entre los relojes y Asis (ver <see cref="PlanCopias"/>):
/// - Cada 10 minutos, por reloj: lee lo que Asis no tiene de las personas activas (copia de seguridad) y pide las copias de
///   las ordenes de enrolamiento pendientes. Si alguien activo ficho en un reloj donde su lista no lo tiene (lo acaban de
///   enrolar), se vuelve a leer la lista de ese reloj (como mucho una vez por hora) para copiar su cara enseguida.
/// - Cada minuto: escribe las copias pendientes (reloj_copias), sin pisar nada; si la persona esta bloqueada, inhabilitada.
/// La cara y las huellas se leen y escriben con la version VARIANT del SDK (_GetEnrollData/_SetEnrollData), que no falla.
/// </summary>
public sealed partial class ServicioFichadas
{
    private static readonly TimeSpan CadaCopias = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ReintentoCopias = TimeSpan.FromMinutes(10);
    private const int MaxIntentosCopia = 6;
    /// <summary>Tope por reloj en cada pasada del lector (el resto queda para la siguiente).</summary>
    private const int MaxLecturas = 150, MaxEscrituras = 60;
    private DateTime ultimaRevisionCopias;
    /// <summary>Lecturas que fallaron: no se reintentan hasta el dia siguiente (reloj, numero, respaldo).</summary>
    private readonly Dictionary<(int, int, int), DateTime> lecturasFallidas = [];
    private readonly Dictionary<int, DateTime> listaPedidaPorFichada = [];

    private async Task CopiasAsync(AsistenciaContext db, CancellationToken ct)
    {
        if (DateTime.Now - ultimaRevisionCopias >= CadaCopias)
        {
            ultimaRevisionCopias = DateTime.Now;
            var relojes = await db.Relojes.Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n).ToListAsync(ct);
            foreach (var reloj in relojes.Where(ListaBuena))
            {
                ct.ThrowIfCancellationRequested();
                await PedirListaSiHayEnroladosNuevosAsync(db, reloj, ct);
                await RespaldarAsync(db, reloj, ct);
            }
            await PedirCopiasDeEnrolamientoAsync(db, ct);
        }
        await EscribirCopiasAsync(db, ct);
    }

    private static bool ListaBuena(Reloj r) => !r.ListaRechazada && r.UsuariosResultado?.EndsWith("personas enroladas.") == true;

    private static async Task<List<PlanCopias.Enrolado>> EnroladosAsync(AsistenciaContext db, int relojId, CancellationToken ct) =>
        (await db.RelojEnrolados.Where(x => x.RelojId == relojId).ToListAsync(ct))
            .Select(x => new PlanCopias.Enrolado(x.NumeroReloj, PlanCopias.Respaldos(x.Respaldos), x.Administrador)).ToList();

    /// <summary>Numero de reloj -> empleadoId de las personas activas.</summary>
    private static async Task<Dictionary<int, int>> ActivosAsync(AsistenciaContext db, CancellationToken ct) =>
        await db.Empleados.Where(e => e.Activo).ToDictionaryAsync(e => e.NumeroReloj, e => e.Id, ct);

    /// <summary>empleadoId -> respaldos del reloj que Asis tiene guardados (conDatos: solo los que se pueden escribir).</summary>
    private static async Task<Dictionary<int, IReadOnlySet<int>>> EnAsisAsync(AsistenciaContext db, bool conDatos, CancellationToken ct)
    {
        var filas = await db.PlantillasBiometricas.Select(p => new { p.EmpleadoId, p.Tipo, p.Indice, ConDatos = p.Datos.Length > 0 }).ToListAsync(ct);
        return filas.Where(p => !conDatos || p.ConDatos)
            .Select(p => (p.EmpleadoId, Respaldo: PlanCopias.Respaldo(p.Tipo, p.Indice)))
            .Where(p => p.Respaldo != null)
            .GroupBy(p => p.EmpleadoId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<int>)g.Select(p => p.Respaldo!.Value).ToHashSet());
    }

    /// <summary>
    /// Alguien activo ficho en este reloj y su lista no lo tiene: lo acaban de enrolar. Se vuelve a leer la lista (como mucho una
    /// vez por hora) para que su cara llegue a Asis y a los otros relojes de su orden enseguida, sin esperar a la madrugada.
    /// </summary>
    private async Task PedirListaSiHayEnroladosNuevosAsync(AsistenciaContext db, Reloj reloj, CancellationToken ct)
    {
        if (reloj.UsuariosLeidosEn is not DateTime leida || DateTime.Now - leida < TimeSpan.FromHours(1)) return;
        if (listaPedidaPorFichada.TryGetValue(reloj.Id, out var pedida) && DateTime.Now - pedida < TimeSpan.FromHours(1)) return;
        var enLista = db.RelojEnrolados.Where(x => x.RelojId == reloj.Id).Select(x => x.NumeroReloj);
        bool hayNuevos = await db.FichadasOriginales
            .AnyAsync(f => f.RelojId == reloj.Id && f.FechaHora >= leida.AddMinutes(-5) && !enLista.Contains(f.UsuarioIdRaw)
                && db.Empleados.Any(e => e.Activo && e.NumeroReloj == f.UsuarioIdRaw), ct);
        if (!hayNuevos) return;
        listaPedidaPorFichada[reloj.Id] = DateTime.Now;
        reloj.UsuariosLeidosEn = null; // el proximo minuto se lee la lista
        await db.SaveChangesAsync(ct);
        log.LogInformation("{Reloj}: alguien recien enrolado ficho; se vuelve a leer la lista de usuarios.", reloj.Nombre);
    }

    /// <summary>Copia de seguridad: lee del reloj lo que Asis no tiene de las personas activas y lo guarda.</summary>
    private async Task RespaldarAsync(AsistenciaContext db, Reloj reloj, CancellationToken ct)
    {
        var ahora = DateTime.Now;
        foreach (var k in lecturasFallidas.Where(kv => ahora - kv.Value > TimeSpan.FromHours(20)).Select(kv => kv.Key).ToList()) lecturasFallidas.Remove(k);
        var activos = await ActivosAsync(db, ct);
        var faltantes = PlanCopias.Faltantes(await EnroladosAsync(db, reloj.Id, ct), activos, await EnAsisAsync(db, conDatos: false, ct))
            .Where(p => !lecturasFallidas.ContainsKey((reloj.Id, p.NumeroReloj, p.Respaldo))).ToList();
        int restantes = Math.Max(0, faltantes.Count - MaxLecturas);
        faltantes = faltantes.Take(MaxLecturas).ToList();
        if (faltantes.Count == 0) return;

        Directory.CreateDirectory(op.CarpetaCsv);
        var entrada = Path.Combine(op.CarpetaCsv, $"leer-respaldo_reloj{reloj.Id}.txt");
        var salida = Path.Combine(op.CarpetaCsv, $"leido-respaldo_reloj{reloj.Id}.dat");
        int guardadas = 0, errores = 0;
        string? falla = null;
        try
        {
            await File.WriteAllLinesAsync(entrada, faltantes.Select(p => $"{p.NumeroReloj};{p.Respaldo}"), ct);
            var l = await EjecutarLectorAsync(reloj, "--leer-respaldo", ct, entrada, salida);
            // LECTURA_RESULTADO: usuario;respaldo;OK|NO_ESTA|ADMIN|ERROR
            var resultados = new Dictionary<(int, int), string>();
            foreach (var x in l.Lineas.Where(x => x.Contains("LECTURA_RESULTADO: ")))
            {
                var p = x[(x.IndexOf("LECTURA_RESULTADO: ") + 19)..].Trim().Split(';');
                if (p.Length >= 3 && int.TryParse(p[0], CultureInfo.InvariantCulture, out var n) && int.TryParse(p[1], CultureInfo.InvariantCulture, out var b))
                    resultados[(n, b)] = p[2].Split(' ')[0];
            }
            if (!l.Ok && resultados.Count == 0) falla = l.Resultado;

            var leidas = File.Exists(salida) ? await File.ReadAllLinesAsync(salida, ct) : [];
            var personas = faltantes.Select(f => f.EmpleadoId).Distinct().ToList();
            var existentes = await db.PlantillasBiometricas.Where(p => personas.Contains(p.EmpleadoId)).ToListAsync(ct);
            var porPersona = new Dictionary<int, List<string>>();
            foreach (var linea in leidas)
            {
                // usuario;respaldo;numero;base64
                var p = linea.Split(';');
                if (p.Length != 4 || !int.TryParse(p[0], CultureInfo.InvariantCulture, out var n) || !int.TryParse(p[1], CultureInfo.InvariantCulture, out var b)
                    || !activos.TryGetValue(n, out var id) || PlanCopias.Plantilla(b) is not (string tipo, int indice)) continue;
                byte[] datos;
                if (tipo is TipoPlantilla.Cara or TipoPlantilla.Huella)
                {
                    try { datos = Convert.FromBase64String(p[3]); } catch (FormatException) { continue; }
                    if (datos.Length == 0 || datos.Length % 4 != 0) continue;
                }
                else
                {
                    if (!int.TryParse(p[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var numero) || numero == 0) continue;
                    if (tipo == TipoPlantilla.Tarjeta) { datos = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(datos, numero); }
                    else datos = Encoding.UTF8.GetBytes(proteccion.Cifrar(numero.ToString(CultureInfo.InvariantCulture)));
                }
                var actual = existentes.FirstOrDefault(x => x.EmpleadoId == id && x.Tipo == tipo && x.Indice == indice);
                // La tarjeta la maneja Asis: si ya tiene una (o se la quitaron desde Asis), no se cambia por la del reloj.
                if (actual != null && (actual.Datos.Length > 0 || tipo == TipoPlantilla.Tarjeta)) continue;
                var ahoraUtc = DateTime.UtcNow;
                if (actual == null)
                {
                    actual = new PlantillaBiometrica { EmpleadoId = id, Tipo = tipo, Indice = indice, Datos = datos, Origen = reloj.Nombre, CreadoEn = ahoraUtc, ActualizadoEn = ahoraUtc };
                    db.PlantillasBiometricas.Add(actual);
                    existentes.Add(actual);
                }
                else { actual.Datos = datos; actual.Origen = reloj.Nombre; actual.HashOrigen = null; actual.ActualizadoEn = ahoraUtc; }
                if (!porPersona.TryGetValue(id, out var lista)) porPersona[id] = lista = [];
                lista.Add(PlanCopias.Nombre(b));
                guardadas++;
            }
            // Lo que no quedo guardado (error, ya no estaba, administrador) no se vuelve a intentar hasta mañana.
            var guardados = existentes.Select(x => (x.EmpleadoId, PlanCopias.Respaldo(x.Tipo, x.Indice))).ToHashSet();
            foreach (var f in faltantes.Where(f => !guardados.Contains((f.EmpleadoId, f.Respaldo == 10 ? PlanCopias.Clave : f.Respaldo))))
            {
                lecturasFallidas[(reloj.Id, f.NumeroReloj, f.Respaldo)] = ahora;
                if (resultados.GetValueOrDefault((f.NumeroReloj, f.Respaldo)) is not ("NO_ESTA" or "ADMIN")) errores++;
            }
            var nombres = await db.Empleados.Where(e => porPersona.Keys.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => $"{e.Apellido}, {e.Nombre} ({e.NumeroReloj})", ct);
            foreach (var (id, que) in porPersona)
                Auditar(db, id, $"{nombres.GetValueOrDefault(id)}: se guardó en Asis una copia de su {string.Join(", ", que)} desde el reloj {reloj.Nombre}.");
        }
        finally
        {
            File.Delete(entrada);
            File.Delete(salida);
        }
        reloj.RespaldoEn = DateTime.Now;
        reloj.RespaldoResultado = Corto(falla ?? $"{guardadas} credenciales copiadas a Asis" + (errores > 0 ? $", {errores} no se pudieron leer (se reintenta mañana)" : "")
            + (restantes > 0 ? $"; quedan {restantes} para la próxima pasada." : "."));
        await db.SaveChangesAsync(ct);
        if (falla != null || errores > 0) log.LogError("{Reloj}: copia de seguridad. {Resultado}", reloj.Nombre, reloj.RespaldoResultado);
        else log.LogInformation("{Reloj}: copia de seguridad. {Resultado}", reloj.Nombre, reloj.RespaldoResultado);
    }

    /// <summary>Ordenes de enrolamiento pendientes: pide escribir en ese reloj lo que Asis tiene de la persona.</summary>
    private async Task PedirCopiasDeEnrolamientoAsync(AsistenciaContext db, CancellationToken ct)
    {
        var ordenes = await db.EmpleadoRelojes
            .Where(x => x.EnroladoEn == null && x.Empleado!.Activo && x.Reloj!.Activo && x.Reloj.DescargaDirecta && x.Reloj.Tipo == TipoReloj.Hf19n)
            .Select(x => new { x.EmpleadoId, x.Empleado!.NumeroReloj, x.RelojId, x.Reloj!.Nombre, x.PedidoPor })
            .ToListAsync(ct);
        // Copias de enrolamiento pendientes de alguien que ya no esta activo o ya no tiene ese reloj en la orden: no se hacen.
        var vigentes = ordenes.Select(o => (o.EmpleadoId, o.RelojId)).ToHashSet();
        foreach (var c in await db.RelojCopias.Where(c => c.HechaEn == null && !c.Cancelado && c.Motivo == MotivoCopia.Enrolamiento).ToListAsync(ct))
            if (!vigentes.Contains((c.EmpleadoId, c.RelojId)))
            { c.Cancelado = true; c.Resultado = "Ya no corresponde: la persona no está activa o se quitó el reloj de su orden."; }
        if (ordenes.Count > 0)
        {
            var enAsis = await EnAsisAsync(db, conDatos: true, ct);
            var ids = ordenes.Select(o => o.EmpleadoId).ToList();
            var pedidas = (await db.RelojCopias.Where(c => ids.Contains(c.EmpleadoId) && !c.Cancelado).Select(c => new { c.EmpleadoId, c.RelojId, c.Respaldo }).ToListAsync(ct))
                .ToLookup(c => (c.EmpleadoId, c.RelojId), c => c.Respaldo);
            var relojIds = ordenes.Select(o => o.RelojId).Distinct().ToList();
            var enRelojes = (await db.RelojEnrolados.Where(x => relojIds.Contains(x.RelojId)).ToListAsync(ct)).ToDictionary(x => (x.RelojId, x.NumeroReloj));
            var listas = await db.Relojes.Where(r => relojIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
            foreach (var o in ordenes)
            {
                if (!enAsis.TryGetValue(o.EmpleadoId, out var tiene)) continue; // Asis no tiene nada: se enrola en el reloj, como siempre
                if (!ListaBuena(listas[o.RelojId])) continue; // sin lista leida no se sabe que tiene ese reloj
                var fila = enRelojes.GetValueOrDefault((o.RelojId, o.NumeroReloj));
                var aEscribir = PlanCopias.AEscribir(o.NumeroReloj, PlanCopias.Respaldos(fila?.Respaldos), tiene,
                    pedidas[(o.EmpleadoId, o.RelojId)].ToHashSet(), fila?.Administrador == true);
                foreach (var r in aEscribir)
                    db.RelojCopias.Add(new RelojCopia
                    {
                        RelojId = o.RelojId, EmpleadoId = o.EmpleadoId, NumeroReloj = o.NumeroReloj, Respaldo = r, Motivo = MotivoCopia.Enrolamiento,
                        PedidoEn = DateTime.Now, PedidoPor = o.PedidoPor,
                    });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Escribe en los relojes las copias pendientes (enrolamiento y restauracion).</summary>
    private async Task EscribirCopiasAsync(AsistenciaContext db, CancellationToken ct)
    {
        var limite = DateTime.Now - ReintentoCopias;
        var pendientes = await db.RelojCopias.Include(x => x.Reloj).Include(x => x.Empleado)
            .Where(x => x.HechaEn == null && !x.Cancelado && (x.IntentoEn == null || x.IntentoEn < limite)
                && x.Reloj!.Activo && x.Reloj.DescargaDirecta && x.Reloj.Tipo == TipoReloj.Hf19n)
            .OrderBy(x => x.PedidoEn).ThenBy(x => x.Id).ToListAsync(ct);
        if (pendientes.Count == 0) return;
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        var sancionados = (await SancionadosAsync(db, hoy, ct)).Keys.ToHashSet();

        foreach (var grupo in pendientes.GroupBy(x => x.RelojId))
        {
            ct.ThrowIfCancellationRequested();
            var reloj = grupo.First().Reloj!;
            // Una por persona y respaldo.
            var copias = grupo.GroupBy(x => (x.NumeroReloj, x.Respaldo)).Select(g => g.First()).Take(MaxEscrituras).ToList();
            foreach (var dup in grupo.Except(grupo.GroupBy(x => (x.NumeroReloj, x.Respaldo)).Select(g => g.First())))
            { dup.Cancelado = true; dup.Resultado = "Repetida."; }
            var bloqueados = (await db.RelojBloqueos.Where(b => b.RelojId == reloj.Id).Select(b => b.NumeroReloj).ToListAsync(ct)).ToHashSet();
            var ids = copias.Select(c => c.EmpleadoId).Distinct().ToList();
            var plantillas = (await db.PlantillasBiometricas.Where(p => ids.Contains(p.EmpleadoId)).ToListAsync(ct))
                .ToDictionary(p => (p.EmpleadoId, p.Tipo, p.Indice));

            var lineas = new List<string>();
            foreach (var c in copias)
            {
                var (tipo, indice) = PlanCopias.Plantilla(c.Respaldo)!.Value;
                var p = plantillas.GetValueOrDefault((c.EmpleadoId, tipo, indice));
                string? linea = null;
                if (p != null && p.Datos.Length > 0)
                {
                    int habilitada = bloqueados.Contains(c.NumeroReloj) || sancionados.Contains(c.NumeroReloj) || !c.Empleado!.Activo ? 0 : 1;
                    if (tipo is TipoPlantilla.Cara or TipoPlantilla.Huella)
                        linea = $"{c.NumeroReloj};{c.Respaldo};{habilitada};0;{Convert.ToBase64String(p.Datos)}";
                    else if (tipo == TipoPlantilla.Tarjeta && p.Datos.Length == 4)
                        linea = $"{c.NumeroReloj};{c.Respaldo};{habilitada};{BinaryPrimitives.ReadInt32LittleEndian(p.Datos)};";
                    else if (tipo == TipoPlantilla.Clave && proteccion.Descifrar(Encoding.UTF8.GetString(p.Datos)) is string clave
                             && int.TryParse(clave, NumberStyles.None, CultureInfo.InvariantCulture, out var numero) && numero != 0)
                        linea = $"{c.NumeroReloj};{c.Respaldo};{habilitada};{numero};";
                }
                if (linea == null) { c.Cancelado = true; c.Resultado = "Asis ya no tiene esa copia."; continue; }
                lineas.Add(linea);
            }
            if (lineas.Count == 0) { await db.SaveChangesAsync(ct); continue; }

            Directory.CreateDirectory(op.CarpetaCsv);
            var archivo = Path.Combine(op.CarpetaCsv, $"escribir-respaldo_reloj{reloj.Id}.dat");
            Lectura l;
            try
            {
                await File.WriteAllLinesAsync(archivo, lineas, ct);
                lineas.Clear();
                l = await EjecutarLectorAsync(reloj, "--escribir-respaldo", ct, archivo);
            }
            finally { File.Delete(archivo); }

            // ESCRITURA_RESULTADO: usuario;respaldo;OK|YA_ESTA|ADMIN|ERROR
            var resultados = new Dictionary<(int, int), string>();
            foreach (var x in l.Lineas.Where(x => x.Contains("ESCRITURA_RESULTADO: ")))
            {
                var p = x[(x.IndexOf("ESCRITURA_RESULTADO: ") + 21)..].Trim().Split(';');
                if (p.Length >= 3 && int.TryParse(p[0], CultureInfo.InvariantCulture, out var n) && int.TryParse(p[1], CultureInfo.InvariantCulture, out var b))
                    resultados[(n, b)] = p[2].Split(' ')[0];
            }
            var ahora = DateTime.Now;
            int ok = 0, mal = 0;
            var escritasPorPersona = new Dictionary<int, List<string>>();
            foreach (var c in copias.Where(c => !c.Cancelado))
            {
                c.IntentoEn = ahora;
                c.Intentos++;
                switch (resultados.GetValueOrDefault((c.NumeroReloj, c.Respaldo)))
                {
                    case "OK":
                        c.HechaEn = ahora;
                        c.Resultado = "Copiada desde Asis." + (bloqueados.Contains(c.NumeroReloj) || sancionados.Contains(c.NumeroReloj) ? " Queda inhabilitada: la persona está bloqueada." : "");
                        await ActualizarRespaldoAsync(db, reloj.Id, c.NumeroReloj, c.Respaldo, ct);
                        if (!escritasPorPersona.TryGetValue(c.EmpleadoId, out var lista)) escritasPorPersona[c.EmpleadoId] = lista = [];
                        lista.Add(PlanCopias.Nombre(c.Respaldo));
                        ok++;
                        break;
                    case "YA_ESTA":
                        c.HechaEn = ahora; c.Resultado = "El reloj ya la tenía: no se tocó.";
                        break;
                    case "ADMIN":
                        c.Cancelado = true; c.Resultado = "Es administrador del reloj: no se toca.";
                        break;
                    default:
                        mal++;
                        c.Resultado = Corto(l.Ok ? "El reloj no la aceptó; se reintenta en 10 minutos." : l.Resultado + " Se reintenta en 10 minutos.");
                        if (c.Intentos >= MaxIntentosCopia) { c.Cancelado = true; c.Resultado = Corto($"No se pudo en {c.Intentos} intentos: {c.Resultado}"); }
                        break;
                }
            }
            // Enrolamiento por copia: la orden queda cumplida en ese reloj.
            var cumplidas = copias.Where(c => c.HechaEn != null && c.Motivo == MotivoCopia.Enrolamiento).Select(c => c.EmpleadoId).Distinct().ToList();
            foreach (var o in await db.EmpleadoRelojes.Where(x => x.RelojId == reloj.Id && x.EnroladoEn == null && cumplidas.Contains(x.EmpleadoId)).ToListAsync(ct))
            { o.EnroladoEn = ahora; o.MarcadoPor = "Copia desde Asis"; }
            foreach (var (id, que) in escritasPorPersona)
            {
                var e = copias.First(c => c.EmpleadoId == id).Empleado!;
                var motivo = copias.First(c => c.EmpleadoId == id).Motivo == MotivoCopia.Restauracion ? "restauración del reloj" : "orden de enrolamiento";
                Auditar(db, id, $"{e.Apellido}, {e.Nombre} ({e.NumeroReloj}): se copió su {string.Join(", ", que)} al reloj {reloj.Nombre} desde Asis ({motivo}).");
            }
            await db.SaveChangesAsync(ct);
            if (mal > 0) log.LogError("{Reloj}: copias desde Asis: {Ok} escritas, {Mal} con error.", reloj.Nombre, ok, mal);
            else log.LogInformation("{Reloj}: copias desde Asis: {Ok} escritas.", reloj.Nombre, ok);
        }
    }

    /// <summary>Refleja en la lista de enrolados (hasta la proxima lectura) la credencial recien escrita.</summary>
    private static async Task ActualizarRespaldoAsync(AsistenciaContext db, int relojId, int numero, int respaldo, CancellationToken ct)
    {
        var fila = db.RelojEnrolados.Local.FirstOrDefault(x => x.RelojId == relojId && x.NumeroReloj == numero)
            ?? await db.RelojEnrolados.FirstOrDefaultAsync(x => x.RelojId == relojId && x.NumeroReloj == numero, ct);
        if (fila == null)
            db.RelojEnrolados.Add(new RelojEnrolado { RelojId = relojId, NumeroReloj = numero, Respaldos = respaldo.ToString(CultureInfo.InvariantCulture), LeidoEn = DateTime.Now });
        else
        {
            var r = PlanCopias.Respaldos(fila.Respaldos).ToHashSet();
            r.Add(respaldo);
            fila.Respaldos = string.Join(",", r.Order());
        }
    }
}
