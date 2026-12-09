using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asistencia.Web.Pages;

public class SalirModel(SignInManager<Usuario> ingreso, Auditor auditoria) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        await auditoria.RegistrarAsync(AccionesAuditoria.Salida, null);
        await ingreso.SignOutAsync();
        return RedirectToPage("/Ingresar");
    }
}
