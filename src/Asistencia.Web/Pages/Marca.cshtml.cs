using Asistencia.Datos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asistencia.Web.Pages;

/// <summary>Sirve el logo, la imagen institucional y la portada cargados en Configuracion (tambien en la pantalla de ingreso).</summary>
public class MarcaModel(ConfiguracionSistema configuracion) : PageModel
{
    public async Task<IActionResult> OnGetLogoAsync()
    {
        var cfg = await configuracion.ObtenerAsync();
        if (cfg.LogoBase64 == null || cfg.LogoTipo is not ("image/png" or "image/jpeg")) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return File(Convert.FromBase64String(cfg.LogoBase64), cfg.LogoTipo);
    }

    public async Task<IActionResult> OnGetImagenAsync()
    {
        var cfg = await configuracion.ObtenerAsync();
        if (cfg.ImagenBase64 == null || cfg.ImagenTipo is not ("image/png" or "image/jpeg")) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return File(Convert.FromBase64String(cfg.ImagenBase64), cfg.ImagenTipo);
    }

    public async Task<IActionResult> OnGetPortadaAsync()
    {
        var cfg = await configuracion.ObtenerAsync();
        if (cfg.PortadaBase64 == null || cfg.PortadaTipo is not ("image/png" or "image/jpeg")) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return File(Convert.FromBase64String(cfg.PortadaBase64), cfg.PortadaTipo);
    }
}
