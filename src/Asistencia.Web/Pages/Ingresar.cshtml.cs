using System.ComponentModel.DataAnnotations;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asistencia.Web.Pages;

public class IngresarModel(SignInManager<Usuario> ingreso, UserManager<Usuario> usuarios, Auditor auditoria) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Falta el usuario.")] public string Usuario { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Falta la clave."), DataType(DataType.Password)] public string Clave { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var u = await usuarios.FindByNameAsync(Usuario.Trim());
        if (u is { Activo: false })
        {
            await auditoria.RegistrarAsync(AccionesAuditoria.IngresoFallido, "Usuario deshabilitado.", usuario: Usuario.Trim());
            ModelState.AddModelError("", "El usuario esta deshabilitado.");
            return Page();
        }
        var r = await ingreso.PasswordSignInAsync(Usuario.Trim(), Clave, isPersistent: false, lockoutOnFailure: true);
        if (r.IsLockedOut)
        {
            await auditoria.RegistrarAsync(AccionesAuditoria.IngresoFallido, "Usuario bloqueado por intentos fallidos.", usuario: Usuario.Trim());
            ModelState.AddModelError("", "Demasiados intentos fallidos. Probar de nuevo en 15 minutos.");
            return Page();
        }
        if (!r.Succeeded)
        {
            await auditoria.RegistrarAsync(AccionesAuditoria.IngresoFallido, u == null ? "El usuario no existe." : "Clave incorrecta.", usuario: Usuario.Trim());
            ModelState.AddModelError("", "Usuario o clave incorrectos.");
            return Page();
        }
        u!.UltimoIngreso = DateTime.UtcNow;
        await usuarios.UpdateAsync(u);
        await auditoria.RegistrarAsync(AccionesAuditoria.Ingreso, null, usuario: u.UserName);
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }
}
