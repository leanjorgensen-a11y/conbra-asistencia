using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Anomalias del sistema para los administradores (menu "Estado del sistema"): lo que hay que mirar ya (critico) y lo que
/// conviene revisar (atencion). Todo sale de la base: el panel corre con una cuenta limitada y no ve carpetas ni el NAS.
/// </summary>
public sealed class EstadoSistema(AsistenciaContext db, IMemoryCache cache)
{
    public enum Nivel { Critico, Atencion }
    public sealed record Alerta(Nivel Nivel, string Area, string Titulo, string Detalle, string? Pagina = null, object? Ruta = null);

    /// <summary>Sin respaldo en este tiempo, es critico (el respaldo corre a las 13:00, 19:00 y 23:00).</summary>
    public static readonly TimeSpan RespaldoVencido = TimeSpan.FromHours(26);
    /// <summary>Sin señal del Conector en este tiempo, es critico (la anota cada minuto).</summary>
    public static readonly TimeSpan ConectorCaido = TimeSpan.FromMinutes(5);

    private const string ClaveCriticas = "estado-sistema-criticas";

    /// <summary>
    /// Cantidad de anomalias criticas, para el menu (se recalcula cada 2 minutos). Cada vez que se arman las alertas
    /// (por ejemplo, al abrir Estado del sistema) se actualiza, para que el menu diga lo mismo que la pagina.
    /// </summary>
    public async Task<int> CriticasAsync() =>
        cache.TryGetValue(ClaveCriticas, out int n) ? n : (await AlertasAsync()).Count(a => a.Nivel == Nivel.Critico);

    public async Task<List<Alerta>> AlertasAsync()
    {
        var a = new List<Alerta>();
        var ahora = DateTime.Now;

        // Conector: sin el, no se descargan relojes ni se bloquea a nadie.
        var latido = await db.Latidos.AsNoTracking().FirstOrDefaultAsync(l => l.Servicio == "Conector");
        if (latido == null)
            a.Add(new(Nivel.Atencion, "Conector", "El Conector todavía no anotó señal de vida", "Se empieza a anotar con la versión que trae esta pantalla."));
        else if (ahora - latido.UltimoEn > ConectorCaido)
            a.Add(new(Nivel.Critico, "Conector", "El Conector no responde",
                $"Última señal el {latido.UltimoEn:dd/MM HH:mm}. No se están descargando los relojes. Revisar el servicio Asistencia.Conector en el servidor."));

        // Respaldo diario.
        var respaldo = await db.Respaldos.AsNoTracking().OrderByDescending(r => r.Fecha).FirstOrDefaultAsync();
        if (respaldo == null)
            a.Add(new(Nivel.Atencion, "Respaldos", "Todavía no hay respaldos anotados", "El respaldo diario los anota desde su próxima ejecución (13:00, 19:00 o 23:00)."));
        else
        {
            if (ahora - respaldo.Fecha > RespaldoVencido)
                a.Add(new(Nivel.Critico, "Respaldos", "No hay respaldo reciente de la base",
                    $"El último es del {respaldo.Fecha:dd/MM/yyyy HH:mm}. Revisar la tarea \"Asistencia - Respaldo diario\" en el servidor."));
            if (respaldo.NasOk == false)
                a.Add(new(Nivel.Critico, "Respaldos", "El último respaldo no llegó al NAS", respaldo.Mensaje ?? "Ver C:\\Asistencia\\Respaldos\\respaldo.log en el servidor."));
            else if (respaldo.NasOk == null)
                a.Add(new(Nivel.Atencion, "Respaldos", "El respaldo queda solo en el servidor", "No hay un NAS registrado: si se rompe el disco, se pierde la base."));
        }

        // Disco del servidor (donde estan la base y los respaldos).
        try
        {
            var disco = new DriveInfo(OperatingSystem.IsWindows() ? "C" : "/");
            double libre = disco.AvailableFreeSpace / (double)disco.TotalSize;
            if (libre < 0.10 || disco.AvailableFreeSpace < 5L * 1024 * 1024 * 1024)
                a.Add(new(libre < 0.05 ? Nivel.Critico : Nivel.Atencion, "Servidor", "Queda poco espacio en el disco",
                    $"Libres {disco.AvailableFreeSpace / 1024d / 1024 / 1024:N1} GB de {disco.TotalSize / 1024d / 1024 / 1024:N0} GB ({libre:P0})."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        // Cortes del servidor en las ultimas 24 horas.
        var ayer = ahora.AddHours(-24);
        foreach (var c in await db.CortesServidor.AsNoTracking().Where(c => c.Hasta >= ayer && c.Tipo != TipoCorte.Conector).OrderByDescending(c => c.Desde).ToListAsync())
            a.Add(new(Nivel.Atencion, "Servidor", TipoCorte.Nombre(c.Tipo),
                $"Del {c.Desde:dd/MM HH:mm} al {c.Hasta:dd/MM HH:mm} ({Duracion(c.Hasta - c.Desde)}). {c.Motivo}"));

        // Relojes.
        var relojes = await db.Relojes.AsNoTracking().Where(r => r.Activo && r.DescargaDirecta).OrderBy(r => r.Nombre).ToListAsync();
        foreach (var r in relojes)
        {
            var ruta = new { id = r.Id };
            if (r.UltimaDescargaEn is DateTime d && !r.UltimaDescargaOk)
                a.Add(new(Nivel.Critico, "Relojes", $"{r.Nombre}: no se puede descargar", $"Último intento {d:dd/MM HH:mm}: {r.UltimaDescargaResultado}", "/Configuracion/RelojEditar", ruta));
            else if (r.UltimaDescargaEn == null || ahora - r.UltimaDescargaEn > (r.DescargaDesde != null ? TimeSpan.FromHours(26) : TimeSpan.FromMinutes(Math.Max(60, 3 * r.IntervaloMinutos))))
                a.Add(new(Nivel.Critico, "Relojes", $"{r.Nombre}: descarga atrasada", $"Última descarga {r.UltimaDescargaEn?.ToString("dd/MM HH:mm") ?? "nunca"}.", "/Configuracion/RelojEditar", ruta));
            if (r.DesfaseSegundos is int s && Math.Abs(s) > 120 && r.DesfaseLeidoEn > ahora.AddDays(-1))
                a.Add(new(Nivel.Atencion, "Relojes", $"{r.Nombre}: la hora está corrida", $"{HoraReloj.Texto(s)} (medido el {r.DesfaseLeidoEn:dd/MM HH:mm}). Se corrige sola (enseguida si pasa de 5 minutos, si no a las 3 y a las 10), o con \"Poner en hora\".", "/Configuracion/RelojEditar", ruta));
            // Lo que sigue (enrolados, bloqueos, copias) todavia es solo de los HF19N.
            if (r.Tipo != TipoReloj.Hf19n) continue;
            if (r.ListaRechazada)
                a.Add(new(Nivel.Critico, "Relojes", $"{r.Nombre}: el reloj vino casi vacío", $"{r.UsuariosResultado} Si lo borraron o lo cambiaron, restauralo.", "/Configuracion/Copias", new { reloj = r.Id }));
            else if (r.UsuariosLeidosEn != null && r.UsuariosResultado?.EndsWith("personas enroladas.") != true)
                a.Add(new(Nivel.Atencion, "Relojes", $"{r.Nombre}: no se pudo leer quién está enrolado", $"{r.UsuariosLeidosEn:dd/MM HH:mm}: {r.UsuariosResultado} Mientras tanto no se bloquea a nadie en ese reloj.", "/Configuracion/Bloqueos"));
            if (r.BloqueosResultado is string b && (b.Contains("con error") || !char.IsDigit(b[0])))
                a.Add(new(Nivel.Atencion, "Relojes", $"{r.Nombre}: bloqueos con error", $"{r.BloqueosEn:dd/MM HH:mm}: {b}", "/Configuracion/Bloqueos"));
            if (r.RespaldoResultado is string rr && rr.Contains("no se pudieron"))
                a.Add(new(Nivel.Atencion, "Relojes", $"{r.Nombre}: credenciales que no se pudieron copiar a Asis", $"{r.RespaldoEn:dd/MM HH:mm}: {rr}", "/Configuracion/Copias", new { reloj = r.Id }));
        }

        // Relojes que pierden la hora seguido: pila gastada.
        var mes = ahora.AddDays(-PilaReloj.DiasMirados);
        var ajustes = (await db.RelojAjustes.AsNoTracking().Where(x => x.En > mes && x.DesfaseSegundos != null).ToListAsync())
            .ToLookup(x => x.RelojId);
        foreach (var r in relojes.Where(r => PilaReloj.HayQueCambiarla(ajustes[r.Id], ahora)))
        {
            var perdidas = PilaReloj.Perdidas(ajustes[r.Id], ahora);
            a.Add(new(Nivel.Atencion, "Relojes", $"{r.Nombre}: cambiar la pila",
                $"Perdió la hora {perdidas.Count} días en los últimos {PilaReloj.DiasMirados} ({PilaReloj.Detalle(perdidas)}). Con cada corte de luz vuelve con la hora mal hasta que Asis lo corrige.",
                "/Gestion/Reloj", new { id = r.Id }));
        }

        // Escrituras en los relojes que no salen.
        var hora = ahora.AddHours(-1);
        foreach (var t in await db.RelojTarjetas.AsNoTracking().Where(t => t.GrabadaEn == null && !t.Cancelado && t.IntentoEn != null && t.PedidoEn < hora)
                     .Select(t => new { t.EmpleadoId, t.Empleado!.Apellido, t.Empleado.Nombre, Reloj = t.Reloj!.Nombre, t.Resultado }).ToListAsync())
            a.Add(new(Nivel.Atencion, "Relojes", $"Tarjeta sin grabar: {t.Apellido}, {t.Nombre}", $"En {t.Reloj}. {t.Resultado}", "/Empleado", new { id = t.EmpleadoId }));
        var semana = ahora.AddDays(-7);
        var copias = await db.RelojCopias.AsNoTracking()
            .Where(c => (c.HechaEn == null && !c.Cancelado && c.Intentos > 0 && c.PedidoEn < hora) || (c.Cancelado && c.Intentos > 0 && c.IntentoEn > semana))
            .GroupBy(c => c.Reloj!.Nombre).Select(g => new { Reloj = g.Key, Cantidad = g.Count(), g.First().RelojId }).ToListAsync();
        foreach (var c in copias)
            a.Add(new(Nivel.Atencion, "Relojes", $"{c.Reloj}: copias desde Asis que no se pudieron escribir", $"{c.Cantidad} credenciales (cara, huella, tarjeta o clave).", "/Configuracion/Copias", new { reloj = c.RelojId }));

        // Importaciones de fichadas que fallaron (las ultimas 24 horas).
        var ayerUtc = DateTime.UtcNow.AddHours(-24); // IniciadaEn se guarda en UTC
        var fallidas = await db.Importaciones.AsNoTracking().Where(i => i.Estado == EstadoImportacion.Error && i.IniciadaEn >= ayerUtc).CountAsync();
        if (fallidas > 0)
            a.Add(new(Nivel.Critico, "Fichadas", "Archivos de fichadas que no se pudieron importar", $"{fallidas} en las últimas 24 horas. Quedan en la carpeta del lector y se reintentan."));

        cache.Set(ClaveCriticas, a.Count(x => x.Nivel == Nivel.Critico), TimeSpan.FromMinutes(2));
        return a.OrderBy(x => x.Nivel).ThenBy(x => x.Area).ToList();
    }

    public static string Duracion(TimeSpan t) => t.TotalMinutes < 60 ? $"{t.TotalMinutes:F0} min"
        : t.TotalHours < 48 ? $"{(int)t.TotalHours} h {t.Minutes:00} min" : $"{t.TotalDays:F1} días";
}
