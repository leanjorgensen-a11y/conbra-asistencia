using System.Diagnostics.Eventing.Reader;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Señal de vida del Conector (cada minuto, en la tabla latidos) y registro de los cortes: al arrancar, si la ultima señal es
/// de hace mas de <see cref="Hueco"/>, anota el periodo apagado. Si Windows arranco despues de esa señal, fue el servidor
/// (apagado normal, reinicio o apagado inesperado, segun el registro de eventos de Windows); si no, solo el Conector.
/// La primera vez tambien anota los arranques del servidor de los ultimos 90 dias que figuran en el registro de Windows.
/// </summary>
public sealed class ServicioLatido(IServiceScopeFactory scopes, ILogger<ServicioLatido> log) : BackgroundService
{
    public const string Nombre = "Conector";
    private static readonly TimeSpan Hueco = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var inicio = DateTime.Now;
        var equipoInicio = inicio - TimeSpan.FromMilliseconds(Environment.TickCount64);
        try { await AlArrancarAsync(inicio, equipoInicio, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "No se pudo anotar el corte al arrancar."); }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
                await db.Latidos.Where(l => l.Servicio == Nombre).ExecuteUpdateAsync(s => s.SetProperty(l => l.UltimoEn, DateTime.Now), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogWarning(ex, "No se pudo anotar la señal de vida."); }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task AlArrancarAsync(DateTime inicio, DateTime equipoInicio, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
        if (!await db.CortesServidor.AnyAsync(ct)) await HistorialAsync(db, inicio, ct);

        var latido = await db.Latidos.FindAsync([Nombre], ct);
        if (latido != null && inicio - latido.UltimoEn > Hueco)
        {
            var corte = new CorteServidor { Desde = latido.UltimoEn, Hasta = inicio, Tipo = TipoCorte.Conector, Origen = "LATIDO" };
            if (equipoInicio > latido.UltimoEn)
            {
                // El servidor se apago o reinicio: el corte va hasta que arranco Windows, y el motivo sale de sus eventos.
                corte.Hasta = equipoInicio;
                (corte.Tipo, corte.Motivo) = Motivo(latido.UltimoEn, equipoInicio.AddMinutes(10));
            }
            db.CortesServidor.Add(corte);
            log.LogWarning("Corte registrado: {Tipo} del {Desde:dd/MM HH:mm} al {Hasta:dd/MM HH:mm}. {Motivo}", TipoCorte.Nombre(corte.Tipo), corte.Desde, corte.Hasta, corte.Motivo);
        }
        if (latido == null) db.Latidos.Add(latido = new Latido { Servicio = Nombre });
        latido.UltimoEn = inicio;
        latido.IniciadoEn = inicio;
        latido.EquipoIniciadoEn = equipoInicio;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Por que se apago el servidor entre dos momentos, segun el registro System de Windows: 6008 = apagado inesperado,
    /// 1074 = apagado o reinicio pedido (por quien y por que). Sin acceso al registro: solo se sabe que estuvo apagado.
    /// </summary>
    private (string Tipo, string? Motivo) Motivo(DateTime desde, DateTime hasta)
    {
        if (!OperatingSystem.IsWindows()) return (TipoCorte.Apagado, null);
        try
        {
            var eventos = Leer($"*[System[(EventID=6008 or EventID=1074 or EventID=41) and TimeCreated[@SystemTime>='{desde.AddMinutes(-5).ToUniversalTime():o}' and @SystemTime<='{hasta.ToUniversalTime():o}']]]");
            if (eventos.Any(e => e.Id is 6008 or 41)) return (TipoCorte.Inesperado, "Windows registró que el apagado anterior fue inesperado.");
            if (eventos.FirstOrDefault(e => e.Id == 1074) is { } p) return (TipoCorte.Apagado, Pedido(p));
            return (TipoCorte.Apagado, null);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            log.LogWarning("No se pudo leer el registro de eventos de Windows: {Mensaje}", ex.Message);
            return (TipoCorte.Apagado, null);
        }
    }

    /// <summary>Texto de un evento 1074: proceso, usuario, motivo y tipo (apagado o reinicio).</summary>
    private static string Pedido(Evento e)
    {
        string P(int i) => i < e.Datos.Count ? e.Datos[i] : "";
        var proceso = Path.GetFileName(P(0).Split(' ')[0]);
        var texto = $"{(P(4).Contains("restart", StringComparison.OrdinalIgnoreCase) || P(4).Contains("reinic", StringComparison.OrdinalIgnoreCase) ? "Reinicio" : "Apagado")} pedido por {P(6)}"
            + (proceso.Length > 0 ? $" ({proceso})" : "") + (P(2).Length > 0 ? $": {P(2)}" : "") + (P(5).Length > 0 ? $". {P(5)}" : "");
        return texto.Length > 300 ? texto[..300] : texto;
    }

    private sealed record Evento(int Id, DateTime Fecha, List<string> Datos);

    /// <param name="ultimos">Si se indica, lee del mas nuevo al mas viejo y se queda con esa cantidad.</param>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static List<Evento> Leer(string consulta, int? ultimos = null)
    {
        var lista = new List<Evento>();
        using var lector = new EventLogReader(new EventLogQuery("System", PathType.LogName, consulta) { ReverseDirection = ultimos != null });
        for (var r = lector.ReadEvent(); r != null && (ultimos == null || lista.Count < ultimos); r = lector.ReadEvent())
            using (r)
                lista.Add(new Evento(r.Id, r.TimeCreated ?? DateTime.MinValue, r.Properties.Select(p => p.Value?.ToString() ?? "").ToList()));
        return lista;
    }

    /// <summary>
    /// Historial de los ultimos 90 dias: cada arranque de Windows (evento 6005) es el fin de un corte; el comienzo es el ultimo
    /// evento anterior que quedo en el registro (la ultima señal de vida del servidor).
    /// </summary>
    private async Task HistorialAsync(AsistenciaContext db, DateTime ahora, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var desde = ahora.AddDays(-90);
            var arranques = Leer($"*[System[EventID=6005 and TimeCreated[@SystemTime>='{desde.ToUniversalTime():o}']]]").OrderBy(e => e.Fecha).ToList();
            foreach (var a in arranques)
            {
                // Ultimo evento antes del arranque (se busca en las 72 horas previas).
                var antes = Leer($"*[System[EventID!=6005 and TimeCreated[@SystemTime>='{a.Fecha.AddHours(-72).ToUniversalTime():o}' and @SystemTime<'{a.Fecha.AddSeconds(-30).ToUniversalTime():o}']]]", ultimos: 1)
                    .FirstOrDefault();
                if (antes == null) continue;
                var (tipo, motivo) = Motivo(antes.Fecha, a.Fecha.AddMinutes(10));
                db.CortesServidor.Add(new CorteServidor { Desde = antes.Fecha, Hasta = a.Fecha, Tipo = tipo, Motivo = motivo, Origen = "EVENTOS" });
            }
            await db.SaveChangesAsync(ct);
            log.LogInformation("Historial de arranques del servidor: {Cantidad} en los ultimos 90 dias.", arranques.Count);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            log.LogWarning("No se pudo leer el historial de arranques de Windows: {Mensaje}", ex.Message);
        }
    }
}
