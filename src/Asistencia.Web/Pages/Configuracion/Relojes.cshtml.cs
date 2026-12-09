using Asistencia.Datos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class RelojesModel(AsistenciaContext db, ConfiguracionSistema configuracion) : PageModel
{
    public sealed record Fila(int Id, string Nombre, string Ip, int? Puerto, int NumeroEquipo, string Tipo, bool Activo, int? CronosId,
        bool DescargaDirecta, int IntervaloMinutos, TimeOnly? DescargaDesde, TimeOnly? DescargaHasta, DateTime? UltimaReloj, DateTime? UltimaCronos, long Fichadas,
        int? DesfaseSegundos, DateTime? DesfaseLeidoEn, DateTime? PuestaEnHoraEn, string? PuestaEnHoraResultado, string? Asignacion, string? Modelo, string? Firmware);
    public List<Fila> Relojes { get; private set; } = [];
    public int HorasAviso { get; private set; }
    /// <summary>Busca por nombre, IP o numero de equipo.</summary>
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    /// <summary>Desde cuantos segundos de desfase se marca el reloj para revisar (el conector lo corrige si supera 30).</summary>
    public const int DesfaseAviso = 60;

    public async Task OnGetAsync()
    {
        HorasAviso = (await configuracion.ObtenerAsync()).HorasRelojSinDatos;
        Relojes = await db.Database.SqlQuery<Fila>($"""
            SELECT r.id, r.nombre, r.ip, r.puerto, r.numero_equipo, r.tipo, r.activo, r.cronos_id, r.descarga_directa, r.intervalo_minutos, r.descarga_desde, r.descarga_hasta,
                   (SELECT max(f.fecha_hora) FROM fichadas_originales f WHERE f.reloj_id = r.id) AS ultima_reloj,
                   (SELECT max(c.fecha_hora) FROM fichadas_cronos c WHERE c.reloj_id = r.id AND NOT c.borrada_en_cronos) AS ultima_cronos,
                   (SELECT count(*) FROM fichadas_cronos c WHERE c.reloj_id = r.id) + (SELECT count(*) FROM fichadas_originales f WHERE f.reloj_id = r.id) AS fichadas,
                   r.desfase_segundos, r.desfase_leido_en, r.puesta_en_hora_en, r.puesta_en_hora_resultado,
                   (SELECT a.nombre FROM asignaciones a WHERE a.id = r.asignacion_id) AS asignacion, r.modelo, r.firmware
            FROM relojes r ORDER BY r.nombre
            """).ToListAsync();
        var b = Buscar?.Trim();
        if (!string.IsNullOrEmpty(b))
            Relojes = Relojes.Where(r => r.Nombre.Contains(b, StringComparison.OrdinalIgnoreCase) || r.Ip.Contains(b)
                || r.NumeroEquipo.ToString() == b || (r.Asignacion?.Contains(b, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
    }
}
