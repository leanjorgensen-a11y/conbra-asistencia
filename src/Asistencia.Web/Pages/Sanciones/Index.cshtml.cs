using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Sanciones;

/// <summary>Sanciones de todo el personal visible: filtros, pendientes de firma y alta para una persona.</summary>
public class IndexModel(AsistenciaContext db, Alcance alcance) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }
    [BindProperty(SupportsGet = true)] public string? Tipo { get; set; }
    /// <summary>vigentes (por defecto), firmar (pendientes de firma) o anuladas.</summary>
    [BindProperty(SupportsGet = true)] public string? Ver { get; set; }
    /// <summary>Nueva sancion: busqueda de la persona.</summary>
    [BindProperty(SupportsGet = true)] public string? Persona { get; set; }

    public sealed record Fila(Sancion Sancion, Empleado Empleado, bool Firmada);
    public List<Fila> Filas { get; private set; } = [];
    public List<Seccion> Sectores { get; private set; } = [];
    public List<Empleado> Encontrados { get; private set; } = [];
    public Dictionary<string, int> UltimoAnio { get; private set; } = [];
    public int PendientesFirma { get; private set; }
    public DateOnly Hoy { get; } = DateOnly.FromDateTime(DateTime.Today);

    public async Task OnGetAsync()
    {
        if (Ver is not ("firmar" or "anuladas")) Ver = "vigentes";
        Sectores = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        var empleados = await alcance.EmpleadosAsync();
        var q = db.Sanciones.AsNoTracking().Include(s => s.Empleado).ThenInclude(e => e!.Seccion)
            .Where(s => empleados.Any(e => e.Id == s.EmpleadoId));
        var firmadas = db.SancionDocumentos.Select(d => d.SancionId);

        var vigentes = q.Where(s => s.AnuladaEn == null);
        UltimoAnio = await vigentes.Where(s => s.Fecha >= Hoy.AddYears(-1)).GroupBy(s => s.Tipo).ToDictionaryAsync(g => g.Key, g => g.Count());
        PendientesFirma = await vigentes.CountAsync(s => !firmadas.Contains(s.Id));

        q = Ver switch
        {
            "anuladas" => q.Where(s => s.AnuladaEn != null),
            "firmar" => vigentes.Where(s => !firmadas.Contains(s.Id)),
            _ => vigentes,
        };
        if (!string.IsNullOrEmpty(Tipo) && TipoSancion.Nombres.ContainsKey(Tipo)) q = q.Where(s => s.Tipo == Tipo);
        if (Sector != null) q = q.Where(s => s.Empleado!.SeccionId == Sector);
        if (!string.IsNullOrWhiteSpace(Buscar))
        {
            var b = Buscar.Trim();
            q = int.TryParse(b, out var n) ? q.Where(s => s.Empleado!.Legajo == n.ToString("D5") || s.Empleado.NumeroReloj == n)
                : q.Where(s => EF.Functions.ILike(s.Empleado!.Apellido + " " + s.Empleado.Nombre, "%" + b + "%"));
        }
        var lista = await q.OrderByDescending(s => s.Fecha).ThenByDescending(s => s.Id).Take(500)
            .Select(s => new { s, Firmada = firmadas.Contains(s.Id) }).ToListAsync();
        Filas = lista.Select(x => new Fila(x.s, x.s.Empleado!, x.Firmada)).ToList();

        if (!string.IsNullOrWhiteSpace(Persona))
        {
            var b = Persona.Trim();
            var qp = empleados.Include(e => e.Seccion).Where(e => e.Activo);
            qp = int.TryParse(b, out var nl) ? qp.Where(e => e.Legajo == nl.ToString("D5") || e.NumeroReloj == nl)
                : qp.Where(e => EF.Functions.ILike(e.Apellido + " " + e.Nombre, "%" + b + "%"));
            Encontrados = await qp.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).Take(30).ToListAsync();
        }
    }
}
