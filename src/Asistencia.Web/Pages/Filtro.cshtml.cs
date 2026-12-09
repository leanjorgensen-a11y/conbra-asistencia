using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asistencia.Web.Pages;

/// <summary>Guarda el filtro global (Central, Sucursales o todas) que se elige arriba en el menu y vuelve a la misma pantalla.</summary>
public class FiltroModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public IActionResult OnPost(string? valor, string? volver)
    {
        var v = valor == Alcance.Todas || int.TryParse(valor, out _) ? valor! : Alcance.Todas;
        Response.Cookies.Append(Alcance.CookieFiltro, v, new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Lax, IsEssential = true, Expires = DateTimeOffset.UtcNow.AddYears(1),
        });
        return LocalRedirect(Url.IsLocalUrl(volver) ? volver! : "/");
    }
}
