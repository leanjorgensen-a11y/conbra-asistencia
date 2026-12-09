using System.Text.Json;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asistencia.Web.Pages;

/// <summary>Importa el padron de legajos de sueldos: primero muestra que va a hacer, despues aplica (ver <see cref="PadronLegajos"/>).</summary>
public class PadronLegajosModel(PadronLegajos padron) : PageModel
{
    public List<PadronLegajos.Cambio> Cambios { get; private set; } = [];
    public int Filas { get; private set; }
    public int Ilegibles { get; private set; }
    public int Personas { get; private set; }
    /// <summary>Las personas con algo para aplicar (sin los avisos), para mandarlas al confirmar.</summary>
    public string? Datos { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostSimularAsync(IFormFile? archivo)
    {
        if (archivo is not { Length: > 0 }) { TempData["Error"] = "Elegí el archivo de Excel del padrón."; return RedirectToPage(); }
        List<List<string>> hoja;
        try { using var s = archivo.OpenReadStream(); hoja = LectorXlsx.LeerTodas(s); }
        catch (Exception) { TempData["Error"] = "No se pudo leer el archivo: tiene que ser un Excel .xlsx."; return RedirectToPage(); }
        var (personas, filas, ilegibles) = PadronLegajos.Leer(hoja);
        if (personas.Count == 0) { TempData["Error"] = "No encontré legajos: la primera columna tiene que ser el número de legajo."; return RedirectToPage(); }
        Filas = filas; Ilegibles = ilegibles; Personas = personas.Count;
        Cambios = await padron.PlanificarAsync(personas);
        var aplicar = Cambios.Where(c => c.Accion != PadronLegajos.Accion.Aviso).Select(c => c.Persona).ToList();
        Datos = aplicar.Count == 0 ? null : JsonSerializer.Serialize(aplicar);
        return Page();
    }

    public async Task<IActionResult> OnPostAplicarAsync(string datos)
    {
        var personas = JsonSerializer.Deserialize<List<PadronLegajos.Persona>>(datos) ?? [];
        // Se vuelve a planificar contra lo que hay ahora en Asis: si alguien cambio algo despues de la vista previa, manda lo actual.
        var cambios = (await padron.PlanificarAsync(personas)).Where(c => c.Accion != PadronLegajos.Accion.Aviso).ToList();
        var (altas, completados, sectores, bajas) = await padron.AplicarAsync(cambios);
        TempData["Mensaje"] = $"Listo: {altas} altas, {completados} con datos completados, {sectores} cambios de sector y {bajas} bajas por egreso.";
        return RedirectToPage("/Empleados");
    }
}
