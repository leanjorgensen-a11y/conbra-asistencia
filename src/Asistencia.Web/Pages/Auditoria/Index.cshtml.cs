using System.Text.Json;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Auditoria;

/// <summary>Quién hizo qué y cuándo. Solo Administrador. Incluye la purga por fechas para que la tabla no crezca sin límite.</summary>
public class IndexModel(AsistenciaContext db, Servicios.Auditor auditoria) : PageModel
{
    public const int PorPagina = 100;

    [BindProperty(SupportsGet = true)] public DateOnly? Desde { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Hasta { get; set; }
    [BindProperty(SupportsGet = true)] public string? Usuario { get; set; }
    [BindProperty(SupportsGet = true)] public string? Accion { get; set; }
    [BindProperty(SupportsGet = true)] public string? Tabla { get; set; }
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;

    public sealed record Cambio(string Campo, string? Antes, string? Despues);

    public List<RegistroAuditoria> Registros { get; private set; } = [];
    public int Total { get; private set; }
    public int Paginas => Math.Max(1, (Total + PorPagina - 1) / PorPagina);
    public List<string> Usuarios { get; private set; } = [];
    public List<string> Tablas { get; private set; } = [];

    // Para la purga
    public long TotalTabla { get; private set; }
    public DateTime? MasAntiguo { get; private set; }
    public long TamanoBytes { get; private set; }
    public DateOnly HastaMaximo => DateOnly.FromDateTime(DateTime.Today.AddDays(-1));

    public async Task OnGetAsync()
    {
        Desde ??= DateOnly.FromDateTime(DateTime.Today.AddDays(-7));
        Hasta ??= DateOnly.FromDateTime(DateTime.Today);
        if (Pagina < 1) Pagina = 1;

        var q = db.Auditoria.AsNoTracking().Where(x => x.Fecha >= Utc(Desde.Value) && x.Fecha < Utc(Hasta.Value.AddDays(1)));
        if (!string.IsNullOrEmpty(Usuario)) q = q.Where(x => x.Usuario == Usuario);
        if (!string.IsNullOrEmpty(Accion)) q = q.Where(x => x.Accion == Accion);
        if (!string.IsNullOrEmpty(Tabla)) q = q.Where(x => x.Tabla == Tabla);
        if (!string.IsNullOrWhiteSpace(Buscar))
        {
            var t = "%" + Buscar.Trim() + "%";
            q = q.Where(x => EF.Functions.ILike(x.Descripcion ?? "", t) || x.RegistroId == Buscar.Trim() || EF.Functions.ILike(x.Ip ?? "", t));
        }
        Total = await q.CountAsync();
        if (Pagina > Paginas) Pagina = Paginas;
        Registros = await q.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id).Skip((Pagina - 1) * PorPagina).Take(PorPagina).ToListAsync();

        Usuarios = await db.Auditoria.Select(x => x.Usuario).Distinct().OrderBy(x => x).ToListAsync();
        Tablas = await db.Auditoria.Where(x => x.Tabla != null).Select(x => x.Tabla!).Distinct().OrderBy(x => x).ToListAsync();
        TotalTabla = await db.Auditoria.LongCountAsync();
        MasAntiguo = await db.Auditoria.MinAsync(x => (DateTime?)x.Fecha);
        TamanoBytes = await db.Database.SqlQueryRaw<long>("select pg_total_relation_size('seguridad.auditoria') as \"Value\"").SingleAsync();
    }

    /// <summary>Borra los registros entre dos fechas. Nunca el día de hoy, y los registros de purgas anteriores se conservan siempre.</summary>
    public async Task<IActionResult> OnPostPurgarAsync(DateOnly? purgarDesde, DateOnly? purgarHasta, string? motivo)
    {
        if (purgarHasta == null) return Volver(error: "Elegí hasta qué fecha borrar.");
        if (purgarHasta > HastaMaximo) return Volver(error: "No se pueden borrar los registros de hoy: elegí como máximo la fecha de ayer.");
        if (purgarDesde > purgarHasta) return Volver(error: "La fecha desde es posterior a la fecha hasta.");
        if (string.IsNullOrWhiteSpace(motivo)) return Volver(error: "Falta el motivo de la purga.");

        var q = db.Auditoria.Where(x => x.Accion != AccionesAuditoria.Purga && x.Fecha < Utc(purgarHasta.Value.AddDays(1)));
        if (purgarDesde != null) q = q.Where(x => x.Fecha >= Utc(purgarDesde.Value));
        int n = await q.ExecuteDeleteAsync();

        var rango = purgarDesde == null ? $"hasta el {purgarHasta:dd/MM/yyyy}" : $"del {purgarDesde:dd/MM/yyyy} al {purgarHasta:dd/MM/yyyy}";
        await auditoria.RegistrarAsync(AccionesAuditoria.Purga, $"Purga {rango}: {n} registros borrados. Motivo: {motivo.Trim()}", "auditoria",
            cambios: new { Desde = purgarDesde, Hasta = purgarHasta, Borrados = n, Motivo = motivo.Trim() });
        return Volver($"Listo: se borraron {n:N0} registros de auditoría {rango}. El espacio en disco se recupera en el próximo mantenimiento automático de la base.");
    }

    /// <summary>Lo que cambió, campo por campo, para mostrarlo en una tabla.</summary>
    public static List<Cambio> Cambios(RegistroAuditoria r)
    {
        if (string.IsNullOrEmpty(r.Cambios)) return [];
        try
        {
            using var doc = JsonDocument.Parse(r.Cambios);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return [];
            var lista = new List<Cambio>();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("antes", out var antes) && p.Value.TryGetProperty("despues", out var despues))
                    lista.Add(new Cambio(p.Name, Texto(antes), Texto(despues)));
                else if (r.Accion == AccionesAuditoria.Baja)
                    lista.Add(new Cambio(p.Name, Texto(p.Value), null));
                else
                    lista.Add(new Cambio(p.Name, null, Texto(p.Value)));
            }
            return lista;
        }
        catch (JsonException)
        {
            return [new Cambio("(sin formato)", null, r.Cambios)];
        }
    }

    private static string? Texto(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => "Sí",
        JsonValueKind.False => "No",
        JsonValueKind.String when v.TryGetDateTime(out var f) && v.GetString()!.Length > 10 =>
            (f.Kind == DateTimeKind.Utc ? f.ToLocalTime() : f).ToString(f.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm"),
        JsonValueKind.String when DateOnly.TryParseExact(v.GetString(), "yyyy-MM-dd", out var d) => d.ToString("dd/MM/yyyy"),
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Select(Texto)),
        _ => v.GetRawText(),
    };

    public static string Tamano(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{Math.Max(1, bytes / 1024)} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:N1} MB",
        _ => $"{bytes / 1024.0 / 1024 / 1024:N2} GB",
    };

    private static DateTime Utc(DateOnly fecha) => fecha.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

    private IActionResult Volver(string? mensaje = null, string? error = null)
    {
        if (mensaje != null) TempData["Mensaje"] = mensaje;
        if (error != null) TempData["Error"] = error;
        return RedirectToPage();
    }
}
