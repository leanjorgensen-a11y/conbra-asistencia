using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Sanciones;

/// <summary>Sanciones de una persona: cargar una nueva, corregirla, imprimirla, subir la firmada y anularla.</summary>
public class FichaModel(AsistenciaContext db, Alcance alcance, Servicios.Sanciones sanciones) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public Empleado Empleado { get; private set; } = null!;
    public List<Sancion> Lista { get; private set; } = [];
    public DateOnly Hoy { get; } = DateOnly.FromDateTime(DateTime.Today);

    private async Task<Empleado?> EmpleadoAsync() => await (await alcance.PermitidosAsync()).Include(e => e.Seccion).FirstOrDefaultAsync(e => e.Id == Id);
    private async Task<Sancion?> SancionAsync(int sancion) => await db.Sanciones.FirstOrDefaultAsync(s => s.Id == sancion && s.EmpleadoId == Id);
    private IActionResult Volver(string? mensaje = null, string? error = null)
    {
        if (mensaje != null) TempData["Mensaje"] = mensaje;
        if (error != null) TempData["Error"] = error;
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnGetAsync()
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        Empleado = e;
        Lista = await sanciones.DeAsync(Id);
        return Page();
    }

    /// <summary>Hasta calculado para los dias (lo usa el formulario para mostrarlo antes de guardar).</summary>
    public async Task<IActionResult> OnGetHastaAsync(DateOnly desde, int dias)
    {
        var e = await EmpleadoAsync();
        if (e == null || dias < 1 || dias > 60) return new JsonResult(null);
        var hasta = Servicios.Sanciones.CalcularHasta(desde, dias);
        return new JsonResult(new { hasta = hasta.ToString("yyyy-MM-dd"), texto = hasta.ToString("dddd d/MM/yyyy") });
    }

    public async Task<IActionResult> OnPostGuardarAsync(int? sancion, string tipo, DateOnly fecha, string? motivo, string? texto, int dias,
        DateOnly? desde, DateOnly? hasta, IFormFile? documento)
    {
        var e = await EmpleadoAsync();
        if (e == null) return NotFound();
        Sancion? existente = null;
        if (sancion is int sid && (existente = await SancionAsync(sid)) is not { AnuladaEn: null }) return Volver(error: "La sanción no existe o está anulada.");
        var (s, error) = await sanciones.GuardarAsync(e, new DatosSancion(tipo, fecha, motivo, texto, dias, dias > 0 ? desde : null, dias > 0 ? hasta : null), existente);
        if (error != null) return Volver(error: error);
        if (documento is { Length: > 0 } && await sanciones.SubirDocumentoAsync(s!, documento) is string errDoc)
            return Volver(error: $"Se guardó la sanción, pero no el documento: {errDoc}");
        var dicho = s!.Dias > 0 ? $" Los {s.Dias} {(s.Dias == 1 ? "día" : "días")} quedaron en el fichero del {s.Desde:dd/MM} al {s.Hasta:dd/MM}." : "";
        return Volver($"Listo: se guardó {(existente == null ? "la" : "el cambio de la")} sanción.{dicho}");
    }

    public async Task<IActionResult> OnPostDocumentoAsync(int sancion, IFormFile? documento)
    {
        if (await EmpleadoAsync() == null || await SancionAsync(sancion) is not { } s) return NotFound();
        var error = await sanciones.SubirDocumentoAsync(s, documento);
        return error != null ? Volver(error: error) : Volver("Listo: se guardó el documento firmado.");
    }

    public async Task<IActionResult> OnGetDocumentoAsync(int sancion)
    {
        if (await EmpleadoAsync() == null) return NotFound();
        var d = await db.SancionDocumentos.AsNoTracking().FirstOrDefaultAsync(x => x.SancionId == sancion && db.Sanciones.Any(s => s.Id == sancion && s.EmpleadoId == Id));
        if (d == null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(d.Contenido, d.TipoContenido);
    }

    public async Task<IActionResult> OnPostAnularAsync(int sancion, string? motivo)
    {
        if (await EmpleadoAsync() == null || await SancionAsync(sancion) is not { AnuladaEn: null } s) return NotFound();
        if (string.IsNullOrWhiteSpace(motivo)) return Volver(error: "Para anular hay que indicar el motivo.");
        await sanciones.AnularAsync(s, motivo.Trim());
        return Volver("Listo: la sanción quedó anulada" + (s.Dias > 0 ? " y sus días se quitaron del fichero." : "."));
    }
}
