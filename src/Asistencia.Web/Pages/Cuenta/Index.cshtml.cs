using System.ComponentModel.DataAnnotations;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Cuenta;

/// <summary>Mi cuenta: cada usuario cambia sus datos, su foto y su clave. Cualquier perfil puede entrar.</summary>
public class IndexModel(AsistenciaContext db, UserManager<Usuario> usuarios, SignInManager<Usuario> ingreso, Auditor auditoria) : PageModel
{
    public const int FotoMaxKb = Fotos.MaxKb;

    [BindProperty, Required(ErrorMessage = "Falta el nombre."), StringLength(100)] public string NombreCompleto { get; set; } = "";
    [BindProperty, EmailAddress(ErrorMessage = "El correo no es válido."), StringLength(256)] public string? Correo { get; set; }
    [BindProperty, StringLength(40)] public string? Telefono { get; set; }

    [BindProperty, DataType(DataType.Password)] public string? ClaveActual { get; set; }
    [BindProperty, DataType(DataType.Password)] public string? ClaveNueva { get; set; }
    [BindProperty, DataType(DataType.Password)] public string? ClaveRepetida { get; set; }

    public Usuario Usuario { get; private set; } = null!;
    public string Perfil { get; private set; } = "";
    public string Secciones { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await CargarAsync()) return Challenge();
        NombreCompleto = Usuario.NombreCompleto;
        Correo = Usuario.Email;
        Telefono = Usuario.PhoneNumber;
        return Page();
    }

    public async Task<IActionResult> OnPostDatosAsync()
    {
        if (!await CargarAsync()) return Challenge();
        foreach (var k in new[] { nameof(ClaveActual), nameof(ClaveNueva), nameof(ClaveRepetida) }) ModelState.Remove(k);
        if (!ModelState.IsValid) return Page();
        Usuario.NombreCompleto = NombreCompleto.Trim();
        Usuario.Email = string.IsNullOrWhiteSpace(Correo) ? null : Correo.Trim();
        Usuario.PhoneNumber = string.IsNullOrWhiteSpace(Telefono) ? null : Telefono.Trim();
        var r = await usuarios.UpdateAsync(Usuario);
        if (!Errores(r)) return Page();
        TempData["Mensaje"] = "Listo: se guardaron tus datos.";
        return RedirectToPage();
    }

    /// <summary>Tamaño de la pantalla de este usuario (normal o compacto al 75 %). Vuelve a la pagina desde donde se pidio.</summary>
    public async Task<IActionResult> OnPostTamanoAsync(string? tamano, string? volver)
    {
        if (!await CargarAsync()) return Challenge();
        Usuario.Tamano = tamano == TamanoPantalla.Normal ? TamanoPantalla.Normal : TamanoPantalla.Compacto;
        await usuarios.UpdateAsync(Usuario);
        if (!string.IsNullOrEmpty(volver) && Url.IsLocalUrl(volver)) return LocalRedirect(volver);
        TempData["Mensaje"] = Usuario.Tamano == TamanoPantalla.Normal ? "Listo: la pantalla vuelve al tamaño normal." : "Listo: la pantalla queda compacta (75 %).";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostFotoAsync(IFormFile? foto)
    {
        if (!await CargarAsync()) return Challenge();
        var (contenido, tipo, error) = await Fotos.LeerAsync(foto);
        if (error != null) { TempData["Error"] = error; return RedirectToPage(); }

        var actual = await db.UsuarioFotos.FindAsync(Usuario.Id);
        if (actual == null) db.UsuarioFotos.Add(new UsuarioFoto { UsuarioId = Usuario.Id, Contenido = contenido!, Tipo = tipo! });
        else { actual.Contenido = contenido!; actual.Tipo = tipo!; }
        Usuario.FotoActualizada = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = "Listo: se cambió tu foto.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostQuitarFotoAsync()
    {
        if (!await CargarAsync()) return Challenge();
        if (await db.UsuarioFotos.FindAsync(Usuario.Id) is { } foto) db.UsuarioFotos.Remove(foto);
        Usuario.FotoActualizada = null;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = "Listo: se quitó tu foto.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostClaveAsync()
    {
        if (!await CargarAsync()) return Challenge();
        ModelState.Clear();
        if (string.IsNullOrEmpty(ClaveActual)) ModelState.AddModelError(nameof(ClaveActual), "Falta la clave actual.");
        if (string.IsNullOrEmpty(ClaveNueva)) ModelState.AddModelError(nameof(ClaveNueva), "Falta la clave nueva.");
        else if (ClaveNueva != ClaveRepetida) ModelState.AddModelError(nameof(ClaveRepetida), "Las dos claves nuevas no coinciden.");
        else if (ClaveNueva == ClaveActual) ModelState.AddModelError(nameof(ClaveNueva), "La clave nueva tiene que ser distinta de la actual.");
        if (!ModelState.IsValid) { CargarFormulario(); return Page(); }

        // Cambiar la clave renueva el sello de seguridad: las sesiones abiertas en otros equipos se cierran solas.
        var r = await usuarios.ChangePasswordAsync(Usuario, ClaveActual!, ClaveNueva!);
        if (!Errores(r)) { CargarFormulario(); return Page(); }
        Usuario.ClaveCambiadaEn = DateTime.UtcNow;
        await usuarios.UpdateAsync(Usuario);
        await ingreso.RefreshSignInAsync(Usuario);
        await auditoria.RegistrarAsync(AccionesAuditoria.Clave, "Cambió su propia clave.", "usuarios", Usuario.Id);
        TempData["Mensaje"] = "Listo: se cambió tu clave. Las sesiones abiertas en otros equipos se cierran.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCerrarSesionesAsync()
    {
        if (!await CargarAsync()) return Challenge();
        await usuarios.UpdateSecurityStampAsync(Usuario);
        await ingreso.RefreshSignInAsync(Usuario);
        await auditoria.RegistrarAsync(AccionesAuditoria.Salida, "Cerró sus sesiones en otros equipos.", "usuarios", Usuario.Id);
        TempData["Mensaje"] = "Listo: se cierran las sesiones abiertas en otros equipos (en un minuto como máximo).";
        return RedirectToPage();
    }

    /// <summary>Foto de cualquier usuario (para el menú y la lista de usuarios). La versión va en la dirección, así que se puede guardar en cache.</summary>
    public async Task<IActionResult> OnGetFotoAsync(string id)
    {
        var f = await db.UsuarioFotos.AsNoTracking().FirstOrDefaultAsync(x => x.UsuarioId == id);
        if (f == null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=2592000";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(f.Contenido, f.Tipo);
    }

    private async Task<bool> CargarAsync()
    {
        var id = usuarios.GetUserId(User);
        var u = id == null ? null : await db.Users.Include(x => x.Secciones).FirstOrDefaultAsync(x => x.Id == id);
        if (u == null) return false;
        Usuario = u;
        Perfil = (await usuarios.GetRolesAsync(u)).FirstOrDefault() ?? "(sin perfil)";
        Secciones = Perfiles.VeTodo(Perfil) ? "Todos" : u.Secciones.Count == 0 ? "Ninguno" : string.Join(", ", u.Secciones.Select(s => s.Descripcion));
        return true;
    }

    private void CargarFormulario()
    {
        NombreCompleto = Usuario.NombreCompleto;
        Correo = Usuario.Email;
        Telefono = Usuario.PhoneNumber;
    }

    private bool Errores(IdentityResult r)
    {
        foreach (var e in r.Errors) ModelState.AddModelError("", e.Description);
        return r.Succeeded;
    }
}
