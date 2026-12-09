using Microsoft.Extensions.Options;

namespace Asistencia.Conector;

/// <summary>
/// Sincroniza periodicamente relojes, padron, horarios y novedades desde Cronos (cada IntervaloMinutos) y
/// trae las fichadas nuevas mas seguido (cada IntervaloFichadasMinutos; es incremental y liviano), para
/// que el panel muestre el dia al momento. La primera pasada, con la base vacia, trae todo el historial.
/// Si una pasada falla se reintenta a los 5 minutos en lugar de esperar el intervalo completo.
/// Con Padron en false solo se traen las fichadas: los relojes ya quedaron vinculados en las sincronizaciones anteriores.
/// </summary>
public sealed class ServicioCronos(IServiceScopeFactory scopes, IOptions<OpcionesConector> opciones,
    ILogger<ServicioCronos> log) : BackgroundService
{
    private static readonly TimeSpan Reintento = TimeSpan.FromMinutes(5);
    private readonly OpcionesCronos op = opciones.Value.Cronos;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!op.Habilitado) return;
        var intervalo = TimeSpan.FromMinutes(Math.Max(10, op.IntervaloMinutos));
        var intervaloFichadas = TimeSpan.FromMinutes(Math.Clamp(op.IntervaloFichadasMinutos, 1, Math.Max(10, op.IntervaloMinutos)));
        var proximaSincronizacion = DateTime.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            var espera = intervaloFichadas;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (DateTime.UtcNow >= proximaSincronizacion)
                {
                    if (op.Padron)
                    {
                        var r = await scope.ServiceProvider.GetRequiredService<ImportadorCronos>().ImportarAsync(ct);
                        log.LogInformation("Cronos sincronizado: {Resultado}", r);
                    }
                    if (op.Plantillas) await PlantillasAsync(ct);
                    proximaSincronizacion = DateTime.UtcNow + intervalo;
                }
                if (op.Fichadas)
                {
                    var f = await scope.ServiceProvider.GetRequiredService<ImportadorFichadasCronos>().ImportarAsync(false, ct);
                    if (f.Leidas > 0) log.LogInformation("Fichadas de Cronos: {Resultado}", f);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                log.LogError(ex, "Fallo la sincronizacion con Cronos. Se reintenta en {Minutos} minutos.", Reintento.TotalMinutes);
                espera = Reintento;
            }
            try { await Task.Delay(espera, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Copia de caras y huellas, en su propio scope: si falla, se avisa pero no frena el padron ni las fichadas.</summary>
    private async Task PlantillasAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var p = await scope.ServiceProvider.GetRequiredService<ImportadorPlantillasCronos>().ImportarAsync(ct);
            if (p.Nuevas + p.Actualizadas + p.Invalidas > 0) log.LogInformation("Caras, huellas y tarjetas de Cronos: {Resultado}", p);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "No se pudieron copiar las caras, huellas y tarjetas de Cronos.");
        }
    }
}
