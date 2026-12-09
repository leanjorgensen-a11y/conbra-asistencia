using System.Collections.Concurrent;
using System.Diagnostics;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asistencia.Conector;

/// <summary>
/// Cada minuto: descarga los relojes A300 de las sucursales que tienen la descarga directa activada y a los que les toca
/// segun su programacion, y pone en hora los que se desfasaron (en los mismos horarios que los HF19N) o se pidieron desde
/// el panel. Va aparte de ServicioFichadas (los HF19N de Central) para que un enlace lento o un reloj sin respuesta no
/// atrase a la planta, y atiende varios relojes a la vez. Deja el CSV en la misma carpeta, con el mismo formato:
/// ServicioFichadas lo importa en su ciclo. La descarga no toca nada del reloj (CrossChex sigue bajando igual).
/// Tambien abre y cierra el menu de administrador para enrolar en el local (RelojAcceso): cambia el PIN del 999999. Eso va
/// en un ciclo aparte, cada pocos segundos, para no esperar a las descargas (hay alguien en el local esperando); un candado por
/// reloj evita dos conexiones a la vez al mismo A300.
/// </summary>
public sealed class ServicioFichadasSucursales(IServiceScopeFactory scopes, IOptions<OpcionesConector> opciones, Proteccion proteccion,
    ILogger<ServicioFichadasSucursales> log) : BackgroundService
{
    private readonly OpcionesConector op = opciones.Value;
    /// <summary>Una conexion por reloj: la descarga, la puesta en hora y el acceso al menu se turnan.</summary>
    private readonly ConcurrentDictionary<int, SemaphoreSlim> candados = new();
    /// <summary>Relojes con un acceso al menu en curso en este momento (para no lanzarlo dos veces).</summary>
    private readonly ConcurrentDictionary<int, byte> accesosEnCurso = new();
    private static readonly TimeSpan CicloAccesos = TimeSpan.FromSeconds(2);

    private SemaphoreSlim Candado(int relojId) => candados.GetOrAdd(relojId, _ => new SemaphoreSlim(1, 1));

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var accesos = Task.Run(() => CicloAccesosAsync(ct), ct);
        try { await CicloDescargasAsync(ct); }
        finally { try { await accesos; } catch (OperationCanceledException) { } }
    }

    /// <summary>Cada 2 segundos: aperturas y cierres del menu de administrador pendientes, cada uno por su lado.</summary>
    private async Task CicloAccesosAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(CicloAccesos);
        do
        {
            try
            {
                if (!op.LectorA300.Habilitado) continue;
                List<int> relojes;
                await using (var scope = scopes.CreateAsyncScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
                    var ahora = DateTime.Now;
                    relojes = (await db.RelojAccesos.AsNoTracking()
                            .Where(a => a.Estado == EstadoAcceso.Abriendo || a.Estado == EstadoAcceso.Abierto || a.Estado == EstadoAcceso.Cerrando)
                            .ToListAsync(ct))
                        .Where(a => AccesoAdmin.Tarea(a, ahora) != null).Select(a => a.RelojId).Distinct().ToList();
                }
                foreach (var id in relojes.Where(id => accesosEnCurso.TryAdd(id, 0)))
                    _ = Task.Run(async () =>
                    {
                        try { await AtenderAccesoRelojAsync(id, ct); }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                        catch (Exception ex) { log.LogError(ex, "Fallo el acceso al menu del reloj {Id}.", id); }
                        finally { accesosEnCurso.TryRemove(id, out _); }
                    }, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Fallo el ciclo de accesos a los relojes de sucursales."); }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task AtenderAccesoRelojAsync(int id, CancellationToken ct)
    {
        var candado = Candado(id);
        await candado.WaitAsync(ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
            var reloj = await db.Relojes.SingleAsync(r => r.Id == id, ct);
            var acceso = await db.RelojAccesos.Where(a => a.RelojId == id
                    && (a.Estado == EstadoAcceso.Abriendo || a.Estado == EstadoAcceso.Abierto || a.Estado == EstadoAcceso.Cerrando))
                .OrderBy(a => a.PedidoEn).FirstOrDefaultAsync(ct);
            var tarea = acceso == null ? null : AccesoAdmin.Tarea(acceso, DateTime.Now);
            if (acceso != null && tarea != null) await AtenderAccesoAsync(db, reloj, acceso, tarea, ct);
        }
        finally { candado.Release(); }
    }

    private async Task CicloDescargasAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                if (op.LectorA300.Habilitado) await AtenderAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Fallo el ciclo de fichadas de sucursales."); }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private List<TimeOnly> HorariosPuestaEnHora =>
        op.Lector.HorariosPuestaEnHora.Select(h => TimeOnly.TryParse(h, out var t) ? t : (TimeOnly?)null).OfType<TimeOnly>().ToList();

    private async Task AtenderAsync(CancellationToken ct)
    {
        List<int> ids;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
            var ahora = DateTime.Now;
            var horarios = HorariosPuestaEnHora;
            ids = (await db.Relojes.AsNoTracking().Where(r => r.Activo && (r.DescargaDirecta || r.PuestaEnHoraPedida) && r.Tipo == TipoReloj.A300).ToListAsync(ct))
                .Where(r => TocaDescargar(r, ahora) || r.TocaPonerEnHora(ahora, horarios, op.Lector.UmbralDesfaseSegundos))
                .OrderBy(r => r.UltimaDescargaEn ?? DateTime.MinValue).Select(r => r.Id).ToList();
        }
        if (ids.Count == 0) return;
        // Cada reloj, una sola tarea (descarga y despues puesta en hora): el A300 atiende una conexion por vez.
        await Parallel.ForEachAsync(ids, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, op.LectorA300.Simultaneos), CancellationToken = ct },
            async (id, c) => await AtenderRelojAsync(id, c));
    }

    private static bool TocaDescargar(Reloj r, DateTime ahora) => r.TocaDescargar(ahora) || Reintenta(r, ahora);

    /// <summary>
    /// Los A300 atienden una sola conexion: si CrossChex estaba conectado, la descarga falla. No se espera al proximo turno
    /// (puede ser en horas): se reintenta a los <see cref="EsperaReintento"/>.
    /// </summary>
    private static bool Reintenta(Reloj r, DateTime ahora) =>
        r.DescargaDirecta && !r.UltimaDescargaOk && r.UltimaDescargaEn is DateTime u && ahora - u >= EsperaReintento;

    private static readonly TimeSpan EsperaReintento = TimeSpan.FromMinutes(5);

    private async Task AtenderRelojAsync(int id, CancellationToken ct)
    {
        var candado = Candado(id);
        await candado.WaitAsync(ct);
        try { await DescargarYPonerEnHoraAsync(id, ct); }
        finally { candado.Release(); }
    }

    private async Task DescargarYPonerEnHoraAsync(int id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
        var reloj = await db.Relojes.SingleAsync(r => r.Id == id, ct);
        if (TocaDescargar(reloj, DateTime.Now))
        {
            // Unos dias antes de la ultima descarga buena; la primera vez, toda la memoria del reloj.
            DateOnly? desde = reloj.UltimaDescargaOk && reloj.UltimaDescargaEn is DateTime u
                ? DateOnly.FromDateTime(u.AddDays(-Math.Max(1, op.LectorA300.DiasSolapamiento))) : null;
            var l = await EjecutarAsync(reloj, "--descargar", desde, ct);
            reloj.UltimaDescargaEn = DateTime.Now;
            reloj.UltimaDescargaOk = l.Ok;
            reloj.UltimaDescargaResultado = Corto(l.Resultado);
            if (l.Desfase is int d) { reloj.DesfaseSegundos = d; reloj.DesfaseLeidoEn = DateTime.Now; }
            await db.SaveChangesAsync(ct);
        }

        if (reloj.TocaPonerEnHora(DateTime.Now, HorariosPuestaEnHora, op.Lector.UmbralDesfaseSegundos))
        {
            var motivo = reloj.MotivoPuestaEnHora();
            var l = await EjecutarAsync(reloj, "--poner-en-hora", null, ct);
            var resultado = Corto(l.Ok
                ? $"Puesto en hora: {HoraReloj.Texto(l.Desfase, pasado: true)}" + (l.DesfaseDespues is int dd ? $"; quedó {HoraReloj.Texto(dd)}." : ".")
                : l.Resultado);
            db.RelojAjustes.Add(reloj.AnotarPuestaEnHora(motivo, l.Ok, l.Desfase, l.DesfaseDespues, resultado, DateTime.Now));
            if (l.Ok) log.LogInformation("{Reloj}: {Resultado} ({Motivo})", reloj.Nombre, resultado, MotivoAjuste.Texto(motivo));
            else log.LogError("{Reloj}: no se pudo poner en hora. {Resultado}", reloj.Nombre, l.Resultado);
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// Abre o cierra el menu de administrador: le pone al 999999 el PIN del encargado o uno al azar que queda solo en Asis
    /// (cifrado). Abre enseguida, sin descargar antes (una descarga completa tarda minutos y hay alguien esperando); al
    /// cerrar se pide una descarga, para que entre lo que se ficho mientras estuvo abierto. Si abrir falla <see cref="AccesoAdmin.IntentosApertura"/> veces queda "No se pudo abrir"; pero si el reloj
    /// pudo haber tomado el PIN (grabacion sin confirmar) se cierra igual. Cerrar se reintenta hasta que quede.
    /// </summary>
    private async Task AtenderAccesoAsync(AsistenciaContext db, Reloj reloj, RelojAcceso acceso, string tarea, CancellationToken ct)
    {
        var ahora = DateTime.Now;
        acceso.IntentoEn = ahora;
        acceso.Intentos++;
        if (tarea == AccesoAdmin.Abrir)
        {
            var pin = proteccion.Descifrar(acceso.PinCifrado);
            Lectura l = pin == null ? new(false, "No se pudo leer el PIN guardado.", null, null)
                : await EjecutarAsync(reloj, "--pin-admin", null, ct, pin);
            if (l.Ok)
            {
                acceso.Estado = EstadoAcceso.Abierto;
                acceso.AbiertoEn = DateTime.Now;
                acceso.Resultado = Corto($"Abierto: el {AccesoAdmin.Administrador} tiene el PIN del encargado hasta las {acceso.VenceEn:HH:mm}."
                    + (l.Resultado.StartsWith("El reloj no tenía") ? " " + l.Resultado : ""));
                log.LogInformation("{Reloj}: menu de administrador abierto (pedido por {Usuario}).", reloj.Nombre, acceso.PedidoPor);
            }
            else if (l.Incierto)
            {
                acceso.Estado = EstadoAcceso.Cerrando;
                acceso.CierrePedidoEn = DateTime.Now;
                acceso.CerradoPor = "(sin confirmar)";
                acceso.IntentoEn = null; // se cierra en el proximo minuto
                acceso.Resultado = Corto("El reloj no confirmó el PIN; se cierra por las dudas. " + l.Resultado);
            }
            else if (acceso.Intentos >= AccesoAdmin.IntentosApertura)
            {
                acceso.Estado = EstadoAcceso.NoAbrio;
                acceso.PinCifrado = null;
                acceso.Resultado = Corto($"No se pudo abrir ({acceso.Intentos} intentos); el reloj sigue con el PIN de antes. {l.Resultado}");
            }
            else acceso.Resultado = Corto($"Intento {acceso.Intentos} sin éxito, se reintenta en {AccesoAdmin.EsperaReintento.TotalMinutes:0} minutos. {l.Resultado}");
        }
        else
        {
            if (acceso.Estado == EstadoAcceso.Abierto)
            {
                acceso.Estado = EstadoAcceso.Cerrando;
                acceso.CierrePedidoEn = ahora;
                acceso.CerradoPor = "(vencido)";
            }
            var pin = AccesoAdmin.NuevoPin(AccesoAdmin.DigitosCierre);
            var l = await EjecutarAsync(reloj, "--pin-admin", null, ct, pin);
            if (l.Ok)
            {
                acceso.Estado = EstadoAcceso.Cerrado;
                acceso.CerradoEn = DateTime.Now;
                acceso.PinCifrado = null;
                acceso.Resultado = Corto($"Cerrado: el {AccesoAdmin.Administrador} tiene un PIN nuevo que nadie conoce."
                    + (l.Resultado.StartsWith("El reloj no tenía") ? " " + l.Resultado : ""));
                reloj.PinAdminCifrado = proteccion.Cifrar(pin);
                reloj.PinAdminEn = acceso.CerradoEn;
                if (reloj.DescargaDirecta) reloj.PedirDescarga(DateTime.Now); // se descarga en el proximo minuto (lo nuevo, no toda la memoria)
                log.LogInformation("{Reloj}: menu de administrador cerrado.", reloj.Nombre);
            }
            else
            {
                acceso.Resultado = Corto($"No se pudo cerrar todavía (intento {acceso.Intentos}); se reintenta en {AccesoAdmin.EsperaReintento.TotalMinutes:0} minutos. {l.Resultado}");
                log.LogWarning("{Reloj}: no se pudo cerrar el menu de administrador. {Resultado}", reloj.Nombre, l.Resultado);
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Corto(string s) => s.Length > 300 ? s[..300] : s;

    private sealed record Lectura(bool Ok, string Resultado, int? Desfase, int? DesfaseDespues, bool Incierto = false);

    private async Task<Lectura> EjecutarAsync(Reloj reloj, string modo, DateOnly? desde, CancellationToken ct, string? pinAdmin = null)
    {
        if (!File.Exists(op.LectorA300.Ejecutable))
            return new(false, $"No se encuentra el lector en {op.LectorA300.Ejecutable}.", null, null);
        var psi = new ProcessStartInfo(op.LectorA300.Ejecutable, modo)
        {
            WorkingDirectory = Path.GetDirectoryName(op.LectorA300.Ejecutable),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["A300_IP"] = reloj.Ip;
        psi.Environment["A300_PUERTO"] = (reloj.Puerto ?? 5010).ToString();
        psi.Environment["A300_EQUIPO"] = reloj.NumeroEquipo.ToString();
        psi.Environment["A300_SALIDA"] = op.CarpetaCsv;
        if (desde is DateOnly f) psi.Environment["A300_DESDE"] = f.ToString("yyyy-MM-dd");
        if (reloj.SoloRegistrosNuevos) psi.Environment["A300_SOLO_NUEVOS"] = "1";
        // Clave de comunicacion del reloj (campo Clave del panel, cifrada): solo para los que la exigen.
        if (proteccion.Descifrar(reloj.ClaveCifrada) is { Length: > 0 } clave) psi.Environment["A300_CLAVE"] = clave;
        // PIN del administrador: solo por variable de entorno, nunca en los argumentos ni en el registro.
        if (pinAdmin != null)
        {
            psi.Environment["A300_ADMIN_ID"] = AccesoAdmin.Administrador.ToString();
            psi.Environment["A300_ADMIN_PIN"] = pinAdmin;
            // Reloj nuevo o reseteado sin el 999999: se crea como administrador (si no, el menu queda libre para cualquiera).
            psi.Environment["A300_CREAR_SI_FALTA"] = "1";
        }

        if (modo == "--descargar")
            log.LogInformation("Descargando {Reloj} ({Ip}, equipo {Equipo}){Desde}", reloj.Nombre, reloj.Ip, reloj.NumeroEquipo,
                reloj.SoloRegistrosNuevos ? ", solo lo nuevo" : desde is DateOnly x ? $" desde el {x:dd/MM/yyyy}" : ", toda la memoria");
        else if (modo == "--pin-admin")
            log.LogInformation("Cambiando el PIN del administrador de {Reloj} ({Ip}, equipo {Equipo})", reloj.Nombre, reloj.Ip, reloj.NumeroEquipo);
        else
            log.LogInformation("Poniendo en hora {Reloj} ({Ip}, equipo {Equipo})", reloj.Nombre, reloj.Ip, reloj.NumeroEquipo);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar el lector A300.");
        var salida = proc.StandardOutput.ReadToEndAsync(ct);
        _ = proc.StandardError.ReadToEndAsync(ct);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(op.LectorA300.TiempoMaximoSegundos));
        try { await proc.WaitForExitAsync(limite.Token); }
        catch (OperationCanceledException)
        {
            proc.Kill(entireProcessTree: true);
            if (ct.IsCancellationRequested) throw;
            log.LogError("{Reloj}: el lector supero {Seg} s y se cerro.", reloj.Nombre, op.LectorA300.TiempoMaximoSegundos);
            return new(false, $"Sin respuesta en {op.LectorA300.TiempoMaximoSegundos} segundos.", null, null, Incierto: modo == "--pin-admin");
        }

        // Salida del lector: una linea CLAVE=valor por dato (ver LectorA300.cs).
        var valores = (await salida).Split('\n').Select(x => x.Trim()).Where(x => x.Contains('='))
            .GroupBy(x => x[..x.IndexOf('=')]).ToDictionary(g => g.Key, g => g.Last()[(g.Key.Length + 1)..]);
        int? Entero(string clave) => valores.TryGetValue(clave, out var v) && int.TryParse(v, out var n) ? n : null;
        int? desfase = Entero("DESFASE_SEGUNDOS"), despues = Entero("DESFASE_DESPUES_SEGUNDOS");
        // Modelo y firmware que informa el reloj al conectarse: quedan a la vista en Configuracion > Relojes.
        if (valores.TryGetValue("FIRMWARE", out var fw) && fw.Length > 0)
        {
            reloj.Firmware = fw.Length > 30 ? fw[..30] : fw;
            reloj.Modelo = valores.GetValueOrDefault("MODELO") is { } mo ? (mo.Length > 30 ? mo[..30] : mo) : null;
            reloj.TipoFlag = valores.GetValueOrDefault("TIPO_FLAG") is { } tf ? (tf.Length > 12 ? tf[..12] : tf) : null;
            reloj.FirmwareLeidoEn = DateTime.Now;
        }
        if (valores.TryGetValue("AVISO", out var aviso)) log.LogWarning("{Reloj}: {Aviso}", reloj.Nombre, aviso);
        bool incierto = valores.GetValueOrDefault("INCIERTO") == "1";
        string Cuantas() => valores.TryGetValue("ESCRITAS", out var e) ? $" {e} registros{(desde != null ? " nuevos o recientes" : "")}." : "";
        switch (proc.ExitCode)
        {
            case 0 when modo == "--descargar":
                log.LogInformation("{Reloj}: descarga finalizada.{Cuantas}", reloj.Nombre, Cuantas());
                return new(true, "Descarga correcta." + Cuantas(), desfase, despues);
            case 0 when modo == "--pin-admin":
                if (valores.GetValueOrDefault("ADMIN") == "CREADO")
                    log.LogWarning("{Reloj}: no tenia el administrador {Admin}; se creo.", reloj.Nombre, AccesoAdmin.Administrador);
                return new(true, valores.GetValueOrDefault("ADMIN") == "CREADO" ? $"El reloj no tenía el {AccesoAdmin.Administrador}: se creó como administrador."
                    : valores.GetValueOrDefault("PIN_ADMIN") == "SIN_CAMBIOS" ? "El reloj ya tenía ese PIN." : "PIN cambiado y verificado.", null, null);
            case 0:
                return new(true, "Puesto en hora.", desfase, despues);
            case 3:
                // Alguien ficho mientras se descargaba: lo que bajo esta bien, lo que falta entra en la proxima.
                log.LogWarning("{Reloj}: la cantidad cambio durante la descarga.", reloj.Nombre);
                return new(true, "Descargado; alguien fichó durante la descarga y entra en la próxima." + Cuantas(), desfase, despues);
            default:
                var texto = valores.GetValueOrDefault("ERROR") ?? $"Error del lector (codigo {proc.ExitCode}).";
                log.LogError("{Reloj}: el lector termino con codigo {Codigo}. {Texto}", reloj.Nombre, proc.ExitCode, texto);
                return new(false, texto, desfase, despues, incierto);
        }
    }
}
