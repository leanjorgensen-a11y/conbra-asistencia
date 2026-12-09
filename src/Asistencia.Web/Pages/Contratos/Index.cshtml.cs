using System.Globalization;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Contratos;

/// <summary>Vencimientos de contratos: solapas (hoy, para decidir, evaluaciones...), filtros y ajustes.</summary>
public class IndexModel(AsistenciaContext db, Alcance alcance, Servicios.Contratos contratos, ConfiguracionSistema configuracion) : PageModel
{
    [BindProperty(SupportsGet = true)] public string Solapa { get; set; } = "hoy";
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }
    [BindProperty(SupportsGet = true)] public string? Modalidad { get; set; }
    /// <summary>Nuevo contrato a mano: busqueda de la persona.</summary>
    [BindProperty(SupportsGet = true)] public string? Persona { get; set; }
    public List<(Empleado Empleado, bool TieneContrato)> Encontrados { get; private set; } = [];

    public static readonly (string Clave, string Nombre)[] Solapas =
        [("hoy", "Hoy"), ("decidir", "Para decidir"), ("evaluacion", "Evaluaciones"), ("vigente", "Vigentes"), ("sinvenc", "Sin vencimiento"), ("fin", "Finalizados"), ("todos", "Todos")];
    public Dictionary<string, int> Cantidades { get; private set; } = [];
    public List<FilaContrato> Filas { get; private set; } = [];
    public List<Seccion> Sectores { get; private set; } = [];
    public ReglasContratos Reglas { get; private set; } = new();
    public DateOnly Hoy { get; } = DateOnly.FromDateTime(DateTime.Today);

    static bool En(FilaContrato f, string solapa) => solapa switch
    {
        "hoy" => f.Pendiente,
        "evaluacion" => f.Evaluacion?.Clave == "pendiente",
        "todos" => true,
        var g => f.Estado.Grupo == g,
    };

    public async Task OnGetAsync()
    {
        if (Solapas.All(s => s.Clave != Solapa)) Solapa = "hoy";
        Reglas = await contratos.ReglasAsync();
        Sectores = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        var todas = await contratos.ListarAsync(Hoy);
        if (Sector != null) todas = todas.Where(f => f.Empleado.SeccionId == Sector).ToList();
        if (!string.IsNullOrEmpty(Modalidad)) todas = todas.Where(f => f.Contrato.Modalidad == Modalidad).ToList();
        if (!string.IsNullOrWhiteSpace(Buscar))
        {
            var b = Buscar.Trim();
            todas = int.TryParse(b, out var n)
                ? todas.Where(f => f.Empleado.Legajo == n.ToString("D5") || f.Empleado.NumeroReloj == n).ToList()
                : todas.Where(f => $"{f.Empleado.Apellido} {f.Empleado.Nombre}".Contains(b, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        if (!string.IsNullOrWhiteSpace(Persona))
        {
            var b = Persona.Trim();
            var q = (await alcance.EmpleadosAsync()).Include(e => e.Seccion).Where(e => e.Activo);
            q = int.TryParse(b, out var nl) ? q.Where(e => e.Legajo == nl.ToString("D5") || e.NumeroReloj == nl)
                : q.Where(e => EF.Functions.ILike(e.Apellido + " " + e.Nombre, "%" + b + "%"));
            var lista = await q.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).Take(30).ToListAsync();
            var ids = lista.Select(e => e.Id).ToList();
            var con = (await db.Contratos.Where(c => ids.Contains(c.EmpleadoId)).Select(c => c.EmpleadoId).Distinct().ToListAsync()).ToHashSet();
            Encontrados = lista.Select(e => (e, con.Contains(e.Id))).ToList();
        }
        Cantidades = Solapas.ToDictionary(s => s.Clave, s => todas.Count(f => En(f, s.Clave)));
        // Lo mas urgente primero: lo vencido y lo que vence antes.
        Filas = todas.Where(f => En(f, Solapa))
            .OrderBy(f => f.Estado.Grupo == "decidir" ? 0 : 1).ThenBy(f => f.Fin ?? DateOnly.MaxValue).ThenBy(f => f.Empleado.Apellido).ToList();
    }

    public async Task<IActionResult> OnPostMarcarAsync(int contrato, string que, bool valor)
    {
        var c = await db.Contratos.FirstOrDefaultAsync(x => x.Id == contrato);
        if (c == null || !await (await alcance.PermitidosAsync()).AnyAsync(e => e.Id == c.EmpleadoId)) return NotFound();
        await contratos.MarcarAsync(c, que is "consulta" or "pedida" ? que : "evaluacion", valor);
        return RedirectToPage(new { Solapa, Buscar, Sector, Modalidad });
    }

    public async Task<IActionResult> OnPostAjustesAsync(int aviso, int avisoPlazoFijo, int evaluacion, int prueba, bool evaluarIndeterminados)
    {
        if (aviso is < 1 or > 120 || avisoPlazoFijo is < 1 or > 120 || evaluacion is < 1 or > 365 || prueba is < 1 or > 365)
        { TempData["Error"] = "Revisá los valores: los días de aviso entre 1 y 120, la evaluación y el período de prueba entre 1 y 365."; return RedirectToPage(new { Solapa }); }
        string N(int v) => v.ToString(CultureInfo.InvariantCulture);
        await configuracion.GuardarAsync(new Dictionary<string, string?>
        {
            [nameof(ValoresConfiguracion.ContratosAvisoDias)] = N(aviso), [nameof(ValoresConfiguracion.ContratosAvisoPlazoFijoDias)] = N(avisoPlazoFijo),
            [nameof(ValoresConfiguracion.ContratosEvaluacionDias)] = N(evaluacion), [nameof(ValoresConfiguracion.ContratosPruebaDias)] = N(prueba),
            [nameof(ValoresConfiguracion.ContratosEvaluarIndeterminados)] = evaluarIndeterminados ? "S" : "N",
        }, alcance.NombreUsuario);
        TempData["Mensaje"] = "Listo: se guardaron los ajustes de contratos.";
        return RedirectToPage(new { Solapa });
    }
}
