using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Cada minuto le hace ping a todos los relojes activos (Central y locales) y anota si responden: relojes.responde y las caidas
/// en reloj_caidas. Es lo que muestra Gestion > Tablero de relojes. Solo ping (ver EstadoRed): no abre conexion con el reloj.
/// </summary>
public sealed class ServicioPingRelojes(IServiceScopeFactory scopes, ILogger<ServicioPingRelojes> log) : BackgroundService
{
    private readonly ConcurrentDictionary<int, EstadoRed.Seguimiento> seguimiento = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(EstadoRed.Ciclo);
        do
        {
            try { await CicloAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Fallo el ciclo de ping a los relojes."); }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task CicloAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
        var relojes = await db.Relojes.Where(r => r.Activo).ToListAsync(ct);
        var resultados = new ConcurrentDictionary<int, (bool Ok, int? Ms)>();
        await Parallel.ForEachAsync(relojes, new ParallelOptions { MaxDegreeOfParallelism = 20, CancellationToken = ct },
            async (r, c) => resultados[r.Id] = await PingAsync(r.Ip));

        var ahora = DateTime.Now;
        var abiertas = await db.RelojCaidas.Where(c => c.Hasta == null).ToListAsync(ct);
        foreach (var r in relojes)
        {
            var (ok, ms) = resultados[r.Id];
            var previo = seguimiento.GetValueOrDefault(r.Id, new EstadoRed.Seguimiento(0, null));
            var (siguiente, cayo, volvio, desde) = EstadoRed.Aplicar(r, previo, ok, ms, ahora);
            seguimiento[r.Id] = siguiente;
            if (cayo && !abiertas.Any(c => c.RelojId == r.Id))
            {
                db.RelojCaidas.Add(new RelojCaida { RelojId = r.Id, Desde = desde ?? ahora });
                log.LogWarning("{Reloj} ({Ip}) no responde desde las {Desde:HH:mm}.", r.Nombre, r.Ip, desde);
            }
            if (ok)
                foreach (var c in abiertas.Where(c => c.RelojId == r.Id))
                {
                    c.Hasta = ahora;
                    if (volvio) log.LogInformation("{Reloj} ({Ip}) volvio a responder (estuvo caido {Duracion}).", r.Nombre, r.Ip, EstadoRed.Duracion(ahora - c.Desde));
                }
            // Si estuvo caido puede haber sido un corte de luz y el reloj volver con la hora mal: se descarga y se pone
            // en hora enseguida, antes de que fiche la gente (los locales llamaban a la manana para eso).
            if (volvio && r.DescargaDirecta)
            {
                r.PedirDescarga(ahora);
                r.PuestaEnHoraPedida = true;
                r.PuestaEnHoraMotivo = MotivoAjuste.Caida;
                log.LogInformation("{Reloj}: volvio despues de una caida, se pide descarga y puesta en hora.", r.Nombre);
            }
        }
        // Relojes desactivados: su caida abierta se cierra (ya no se miden).
        var activos = relojes.Select(r => r.Id).ToHashSet();
        foreach (var c in abiertas.Where(c => !activos.Contains(c.RelojId))) c.Hasta = ahora;
        await db.SaveChangesAsync(ct);
    }

    private static async Task<(bool, int?)> PingAsync(string ip)
    {
        for (int i = 0; i < EstadoRed.PingsPorCiclo; i++)
        {
            try
            {
                using var ping = new Ping();
                var r = await ping.SendPingAsync(ip, EstadoRed.EsperaPingMs);
                if (r.Status == IPStatus.Success) return (true, (int)r.RoundtripTime);
            }
            catch (PingException) { }
            catch (ArgumentException) { return (false, null); } // IP mal escrita
        }
        return (false, null);
    }
}
