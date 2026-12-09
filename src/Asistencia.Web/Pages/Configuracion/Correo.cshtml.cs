using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Asistencia.Datos;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asistencia.Web.Pages.Configuracion;

public class CorreoModel(ConfiguracionSistema configuracion, Proteccion proteccion, Correo correo, Alcance alcance) : PageModel
{
    [BindProperty, StringLength(120)] public string? SmtpServidor { get; set; }
    [BindProperty, Range(1, 65535)] public int SmtpPuerto { get; set; } = 587;
    [BindProperty] public string SmtpSeguridad { get; set; } = "STARTTLS";
    [BindProperty, StringLength(120)] public string? SmtpUsuario { get; set; }
    [BindProperty] public string? SmtpClave { get; set; }
    [BindProperty, EmailAddress(ErrorMessage = "La dirección del remitente no es válida.")] public string? CorreoRemitente { get; set; }
    [BindProperty] public string? Prueba { get; set; }
    public bool TieneClave { get; private set; }

    public async Task OnGetAsync()
    {
        var c = await configuracion.ObtenerAsync();
        SmtpServidor = c.SmtpServidor; SmtpPuerto = c.SmtpPuerto; SmtpSeguridad = c.SmtpSeguridad;
        SmtpUsuario = c.SmtpUsuario; CorreoRemitente = c.CorreoRemitente; TieneClave = c.SmtpClaveCifrada != null;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        TieneClave = (await configuracion.ObtenerAsync()).SmtpClaveCifrada != null;
        if (SmtpSeguridad is not ("STARTTLS" or "SSL" or "NINGUNA")) ModelState.AddModelError(nameof(SmtpSeguridad), "Opción inválida.");
        if (!ModelState.IsValid) return Page();
        var valores = new Dictionary<string, string?>
        {
            [nameof(ValoresConfiguracion.SmtpServidor)] = SmtpServidor?.Trim(),
            [nameof(ValoresConfiguracion.SmtpPuerto)] = SmtpPuerto.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.SmtpSeguridad)] = SmtpSeguridad,
            [nameof(ValoresConfiguracion.SmtpUsuario)] = SmtpUsuario?.Trim(),
            [nameof(ValoresConfiguracion.CorreoRemitente)] = CorreoRemitente?.Trim(),
        };
        if (!string.IsNullOrEmpty(SmtpClave)) valores[nameof(ValoresConfiguracion.SmtpClaveCifrada)] = proteccion.Cifrar(SmtpClave);
        await configuracion.GuardarAsync(valores, alcance.NombreUsuario);
        TempData["Mensaje"] = "Listo: se guardó la configuración del correo.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostProbarAsync()
    {
        var destinos = Correo.Direcciones(Prueba ?? "");
        if (destinos.Count == 0) { TempData["Error"] = "Escribí una dirección de correo para la prueba."; return RedirectToPage(); }
        try
        {
            await correo.EnviarAsync(destinos, "Prueba de correo", "<p>Si recibiste este mensaje, el envío de informes por correo está funcionando.</p>");
            TempData["Mensaje"] = $"Listo: se envió un correo de prueba a {destinos[0]}. Revisá también la carpeta de spam.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = "No se pudo enviar: " + ex.Message;
        }
        return RedirectToPage();
    }
}
