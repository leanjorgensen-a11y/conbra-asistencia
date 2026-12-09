using System.Diagnostics;
using System.IO.Compression;
using Asistencia.Datos;
using Asistencia.Datos.Carga;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asistencia.Conector;

/// <summary>
/// Cada minuto: descarga los relojes HF19N que tienen la descarga directa activada y a los que les toca
/// segun su programacion (Configuracion > Relojes en el panel), y despues importa todos los CSV pendientes.
/// En cada descarga se mide el desfase de la hora del reloj; en los horarios programados (o cuando se pide desde el
/// panel) se pone en hora el que se desfaso mas del umbral.
/// </summary>
public sealed partial class ServicioFichadas(IServiceScopeFactory scopes, IOptions<OpcionesConector> opciones, Proteccion proteccion,
    ILogger<ServicioFichadas> log) : BackgroundService
{
    private readonly OpcionesConector op = opciones.Value;
    private DateTime ultimaPurga;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                if (op.Lector.Habilitado) await DescargarRelojesAsync(ct);
                await ImportarPendientesAsync(ct);
                if (DateTime.Now - ultimaPurga > TimeSpan.FromHours(6)) { PurgarArchivo(); ultimaPurga = DateTime.Now; }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Fallo el ciclo de fichadas."); }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task DescargarRelojesAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
        var ahora = DateTime.Now;
        var relojes = (await db.Relojes.Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n).ToListAsync(ct))
            .Where(r => r.TocaDescargar(ahora)).OrderBy(r => r.UltimaDescargaEn ?? DateTime.MinValue).ToList();
        foreach (var reloj in relojes)
        {
            ct.ThrowIfCancellationRequested();
            var l = await EjecutarLectorAsync(reloj, "--descargar", ct);
            reloj.UltimaDescargaEn = DateTime.Now;
            reloj.UltimaDescargaOk = l.Ok;
            reloj.UltimaDescargaResultado = Corto(l.Resultado);
            if (l.Desfase is int d) { reloj.DesfaseSegundos = d; reloj.DesfaseLeidoEn = DateTime.Now; }
            await db.SaveChangesAsync(ct);
            // Importar enseguida lo que se acaba de descargar.
            await ImportarPendientesAsync(ct);
        }

        var horarios = op.Lector.HorariosPuestaEnHora.Select(h => TimeOnly.TryParse(h, out var t) ? t : (TimeOnly?)null).OfType<TimeOnly>().ToList();
        ahora = DateTime.Now;
        var aPoner = (await db.Relojes.Where(r => r.Activo && (r.DescargaDirecta || r.PuestaEnHoraPedida) && r.Tipo == TipoReloj.Hf19n).ToListAsync(ct))
            .Where(r => r.TocaPonerEnHora(ahora, horarios, op.Lector.UmbralDesfaseSegundos)).ToList();
        foreach (var reloj in aPoner)
        {
            ct.ThrowIfCancellationRequested();
            var motivo = reloj.MotivoPuestaEnHora();
            var l = await EjecutarLectorAsync(reloj, "--poner-en-hora", ct);
            var resultado = Corto(l.Ok
                ? $"Puesto en hora: {HoraReloj.Texto(l.Desfase, pasado: true)}" + (l.DesfaseDespues is int dd ? $"; quedó {HoraReloj.Texto(dd)}." : ".")
                : l.Resultado);
            db.RelojAjustes.Add(reloj.AnotarPuestaEnHora(motivo, l.Ok, l.Desfase, l.DesfaseDespues, resultado, DateTime.Now));
            if (l.Ok) log.LogInformation("{Reloj}: {Resultado} ({Motivo})", reloj.Nombre, resultado, MotivoAjuste.Texto(motivo));
            else log.LogError("{Reloj}: no se pudo poner en hora. {Resultado}", reloj.Nombre, l.Resultado);
            await db.SaveChangesAsync(ct);
        }

        await UsuariosYBloqueosAsync(db, ct);
        await TarjetasAsync(db, ct);
        await CopiasAsync(db, ct);
    }

    private static string Corto(string s) => s.Length > 300 ? s[..300] : s;

    private sealed record Lectura(bool Ok, string Resultado, int? Desfase, int? DesfaseDespues, string[] Lineas);

    private async Task<Lectura> EjecutarLectorAsync(Reloj reloj, string modo, CancellationToken ct, string? archivo = null, string? salidaArchivo = null)
    {
        var clave = proteccion.Descifrar(reloj.ClaveCifrada) ?? op.Lector.Clave;
        if (string.IsNullOrWhiteSpace(clave))
            return new(false, "Falta la clave de comunicacion del reloj.", null, null, []);
        if (!File.Exists(op.Lector.Ejecutable))
            return new(false, $"No se encuentra el lector en {op.Lector.Ejecutable}.", null, null, []);

        var psi = new ProcessStartInfo(op.Lector.Ejecutable)
        {
            WorkingDirectory = Path.GetDirectoryName(op.Lector.Ejecutable),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add(modo);
        if (archivo != null) psi.ArgumentList.Add(archivo);
        if (salidaArchivo != null) psi.ArgumentList.Add(salidaArchivo);
        psi.Environment["HF19N_CLAVE"] = clave;
        psi.Environment["HF19N_IP"] = reloj.Ip;
        psi.Environment["HF19N_PUERTO"] = (reloj.Puerto ?? 5005).ToString();
        psi.Environment["HF19N_EQUIPO"] = reloj.NumeroEquipo.ToString();

        log.LogInformation(modo switch
        {
            "--descargar" => "Descargando {Reloj} ({Ip}, equipo {Equipo})",
            "--usuarios" => "Leyendo la lista de usuarios de {Reloj} ({Ip}, equipo {Equipo})",
            "--bloqueos" => "Bloqueando o habilitando personas en {Reloj} ({Ip}, equipo {Equipo})",
            "--tarjetas" => "Grabando tarjetas en {Reloj} ({Ip}, equipo {Equipo})",
            "--borrar-usuarios" => "Borrando del reloj {Reloj} ({Ip}, equipo {Equipo}) a quienes llevan 90 días bloqueados",
            "--leer-respaldo" => "Copiando a Asis las credenciales que faltan de {Reloj} ({Ip}, equipo {Equipo})",
            "--escribir-respaldo" => "Copiando credenciales desde Asis al reloj {Reloj} ({Ip}, equipo {Equipo})",
            _ => "Poniendo en hora {Reloj} ({Ip}, equipo {Equipo})",
        }, reloj.Nombre, reloj.Ip, reloj.NumeroEquipo);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar el lector.");
        var salida = proc.StandardOutput.ReadToEndAsync(ct);
        _ = proc.StandardError.ReadToEndAsync(ct);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(op.Lector.TiempoMaximoSegundos));
        try { await proc.WaitForExitAsync(limite.Token); }
        catch (OperationCanceledException)
        {
            proc.Kill(entireProcessTree: true);
            if (ct.IsCancellationRequested) throw;
            log.LogError("{Reloj}: el lector supero {Seg} s y se cerro.", reloj.Nombre, op.Lector.TiempoMaximoSegundos);
            return new(false, $"Sin respuesta en {op.Lector.TiempoMaximoSegundos} segundos.", null, null, []);
        }

        var lineas = (await salida).Split('\n');
        int? desfase = Valor(lineas, "DESFASE_SEGUNDOS:"), despues = Valor(lineas, "DESFASE_DESPUES_SEGUNDOS:");
        switch (proc.ExitCode)
        {
            case 0:
                if (modo == "--descargar") log.LogInformation("{Reloj}: descarga finalizada.", reloj.Nombre);
                return new(true, modo switch { "--descargar" => "Descarga correcta.", "--poner-en-hora" => "Puesto en hora.", _ => "Correcto." },
                    desfase, despues, lineas);
            case 3 when modo == "--descargar":
                log.LogWarning("{Reloj}: el lector genero un CSV para revisar (fechas invalidas o diferencia de conteo).", reloj.Nombre);
                return new(true, "Descargado, con filas para revisar.", desfase, despues, lineas);
            case 4 when modo is "--bloqueos" or "--tarjetas" or "--borrar-usuarios" or "--leer-respaldo" or "--escribir-respaldo":
                // Algunas personas no se pudieron cambiar: cada una trae su resultado y se reintenta en el proximo turno.
                return new(true, "Algunas personas no se pudieron cambiar.", desfase, despues, lineas);
            default:
                var texto = lineas.LastOrDefault(l => l.Contains("ERROR"))?.Trim();
                log.LogError("{Reloj}: el lector termino con codigo {Codigo}. {Texto}", reloj.Nombre, proc.ExitCode, texto);
                return new(false, texto ?? $"Error del lector (codigo {proc.ExitCode}). Ver diagnostico en {op.CarpetaCsv}.", desfase, despues, lineas);
        }
    }

    /// <summary>Valor entero de una linea "HH:mm:ss  CLAVE: n" de la salida del lector (null si no esta).</summary>
    private static int? Valor(string[] lineas, string clave)
    {
        var l = lineas.LastOrDefault(x => x.Contains(clave));
        return l != null && int.TryParse(l[(l.IndexOf(clave) + clave.Length)..].Trim(), out var v) ? v : null;
    }

    private async Task ImportarPendientesAsync(CancellationToken ct)
    {
        if (!Directory.Exists(op.CarpetaCsv)) return;
        // Los .partial no terminan en .csv: el lector solo los renombra a .csv al completar la descarga.
        var archivos = Directory.GetFiles(op.CarpetaCsv, "fichadas_equipo*_*.csv").Order(StringComparer.Ordinal);
        foreach (var ruta in archivos)
        {
            ct.ThrowIfCancellationRequested();
            await using var scope = scopes.CreateAsyncScope();
            var importador = scope.ServiceProvider.GetRequiredService<ImportadorFichadas>();
            try
            {
                var r = await importador.ImportarAsync(ruta, ct);
                log.LogInformation(
                    "{Archivo}: {Leidas} leidas, {Nuevas} nuevas, {Existentes} ya cargadas, {Rechazadas} rechazadas{Previo}",
                    Path.GetFileName(ruta), r.FilasLeidas, r.FilasNuevas, r.FilasExistentes, r.FilasRechazadas,
                    r.YaImportado ? " (archivo ya importado antes)" : "");
                Archivar(ruta);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Queda en la carpeta y se reintenta en el proximo ciclo.
                log.LogError(ex, "No se pudo importar {Archivo}", Path.GetFileName(ruta));
            }
        }
    }

    private string CarpetaArchivo => Path.Combine(op.CarpetaCsv, "importados");

    private void Archivar(string ruta)
    {
        Directory.CreateDirectory(CarpetaArchivo);
        var destino = Path.Combine(CarpetaArchivo, Path.GetFileName(ruta) + ".gz");
        using (var origen = File.OpenRead(ruta))
        using (var gz = new GZipStream(File.Create(destino), CompressionLevel.SmallestSize))
            origen.CopyTo(gz);
        File.Delete(ruta);
    }

    private void PurgarArchivo()
    {
        if (op.RetencionDiasArchivo <= 0 || !Directory.Exists(CarpetaArchivo)) return;
        var limite = DateTime.UtcNow.AddDays(-op.RetencionDiasArchivo);
        foreach (var f in new DirectoryInfo(CarpetaArchivo).EnumerateFiles("*.csv.gz"))
            if (f.LastWriteTimeUtc < limite) f.Delete();
    }
}
