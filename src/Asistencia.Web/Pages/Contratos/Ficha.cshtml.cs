using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Contratos;

/// <summary>Contrato de una persona: el vigente (cargar o corregir, consulta, evaluacion, decision) y el historial.</summary>
public class FichaModel(AsistenciaContext db, Alcance alcance, Servicios.Contratos contratos) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public Empleado Empleado { get; private set; } = null!;
    public FilaContrato? Vigente { get; private set; }
    public List<Contrato> Historial { get; private set; } = [];
    public ReglasContratos Reglas { get; private set; } = new();
    public DateOnly Hoy { get; } = DateOnly.FromDateTime(DateTime.Today);

    private async Task<Empleado?> EmpleadoAsync() => await (await alcance.PermitidosAsync()).Include(e => e.Seccion).FirstOrDefaultAsync(e => e.Id == Id);
    private async Task<Contrato?> ContratoAsync(int contrato) => await db.Contratos.FirstOrDefaultAsync(c => c.Id == contrato && c.EmpleadoId == Id);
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
        Reglas = await contratos.ReglasAsync();
        Historial = await contratos.HistorialAsync(Id);
        if (Historial.Count > 0) Vigente = Servicios.Contratos.Fila(e, Historial[0], Reglas, Hoy, Historial.Any(c => c.Decision == DecisionContrato.Continua));
        return Page();
    }

    public async Task<IActionResult> OnPostGuardarAsync(int? contrato, string modalidad, DateOnly inicio, DateOnly? fin, string? motivo, string? notas)
    {
        if (await EmpleadoAsync() == null) return NotFound();
        string? error;
        if (contrato is int cid && await ContratoAsync(cid) is { } c) error = await contratos.EditarAsync(c, modalidad, inicio, fin, motivo, notas);
        else error = await contratos.CrearAsync(Id, modalidad, inicio, fin, motivo, notas);
        return error != null ? Volver(error: error) : Volver("Listo: se guardó el contrato.");
    }

    public async Task<IActionResult> OnPostMarcarAsync(int contrato, string que, bool valor)
    {
        if (await EmpleadoAsync() == null || await ContratoAsync(contrato) is not { } c) return NotFound();
        await contratos.MarcarAsync(c, que is "consulta" or "pedida" ? que : "evaluacion", valor);
        return Volver();
    }

    public async Task<IActionResult> OnPostDecidirAsync(int contrato, string decision, DateOnly fecha)
    {
        if (await EmpleadoAsync() == null || await ContratoAsync(contrato) is not { } c) return NotFound();
        var (error, mensaje) = await contratos.DecidirAsync(c, decision, fecha, await contratos.ReglasAsync());
        return Volver(mensaje, error);
    }

    public async Task<IActionResult> OnPostQuitarDecisionAsync(int contrato)
    {
        if (await EmpleadoAsync() == null || await ContratoAsync(contrato) is not { } c) return NotFound();
        var error = await contratos.QuitarDecisionAsync(c);
        return error != null ? Volver(error: error) : Volver("Listo: se quitó la decisión.");
    }
}
