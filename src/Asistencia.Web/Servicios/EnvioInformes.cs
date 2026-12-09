using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>Cada minuto revisa los informes programados y envia los que corresponden.</summary>
public sealed class EnvioInformes(IServiceScopeFactory scopes, ILogger<EnvioInformes> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AsistenciaContext>();
                var ahora = DateTime.Now;
                var pendientes = (await db.InformesProgramados.Where(p => p.Activo).ToListAsync(ct))
                    .Where(p => p.ProximoEnvio(p.UltimoEnvioEn ?? p.CreadoEn.ToLocalTime()) <= ahora).ToList();
                foreach (var p in pendientes)
                    await EnviarAsync(scope.ServiceProvider, p, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Fallo el envio de informes programados."); }
        }
    }

    /// <summary>Genera y envia un informe programado; registra el resultado en el propio registro.</summary>
    public static async Task<bool> EnviarAsync(IServiceProvider sp, InformeProgramado p, CancellationToken ct, bool manual = false)
    {
        var db = sp.GetRequiredService<AsistenciaContext>();
        var log = sp.GetRequiredService<ILogger<EnvioInformes>>();
        var def = GeneradorInformes.Buscar(p.Informe);
        try
        {
            if (def == null) throw new InvalidOperationException("El informe ya no existe.");
            var destinos = Correo.Direcciones(p.Destinatarios);
            if (destinos.Count == 0) throw new InvalidOperationException("No hay direcciones de correo válidas.");
            var cfg = await sp.GetRequiredService<ConfiguracionSistema>().ObtenerAsync();
            // Un envio de un sector usa el periodo de la asignacion del sector (los locales, mes calendario); sin sector, el general.
            int? asignacion = p.SeccionId is int sec ? await db.Secciones.Where(s => s.Id == sec).Select(s => s.AsignacionId).FirstOrDefaultAsync(ct) : null;
            int inicio = await GeneradorInformes.InicioPeriodoAsync(db, cfg.InicioPeriodoLiquidacion, asignacion);
            var tabla = await sp.GetRequiredService<GeneradorInformes>()
                .GenerarAsync(def, GeneradorInformes.PeriodoDeEnvio(p, DateTime.Now, inicio), db.Empleados.AsNoTracking());
            await sp.GetRequiredService<Correo>().EnviarAsync(destinos, $"{tabla.Titulo} — {tabla.Periodo}", Correo.Html(tabla, cfg.NombreProducto),
                [($"{tabla.Titulo}.csv", tabla.Csv(), "text/csv")], ct,
                manual ? OrigenCorreo.Manual : OrigenCorreo.Programado, p.Id);
            p.UltimoOk = true;
            p.UltimoResultado = $"Enviado a {destinos.Count} {(destinos.Count == 1 ? "destinatario" : "destinatarios")}.";
            log.LogInformation("Informe {Informe} enviado a {Destinos}", p.Informe, string.Join(", ", destinos));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            p.UltimoOk = false;
            p.UltimoResultado = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
            log.LogError(ex, "No se pudo enviar el informe {Informe}", p.Informe);
        }
        p.UltimoEnvioEn = DateTime.Now;
        await db.SaveChangesAsync(ct);
        return p.UltimoOk;
    }
}
