using System.ComponentModel.DataAnnotations;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Usuarios;

public class EditarModel(AsistenciaContext db, UserManager<Usuario> usuarios, Asistencia.Web.Servicios.Auditor auditoria) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Id { get; set; }
    [BindProperty, Required(ErrorMessage = "Falta el usuario."), StringLength(40)] public string NombreUsuario { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Falta el nombre."), StringLength(100)] public string NombreCompleto { get; set; } = "";
    [BindProperty, Required] public string Perfil { get; set; } = Perfiles.Consulta;
    [BindProperty] public List<int> SeccionIds { get; set; } = [];
    /// <summary>RRHH: asignaciones que puede ver y modificar. Ninguna = todas.</summary>
    [BindProperty] public List<int> AsignacionIds { get; set; } = [];
    public List<Asignacion> Asignaciones { get; private set; } = [];
    [BindProperty] public bool Activo { get; set; } = true;
    [BindProperty, DataType(DataType.Password)] public string? Clave { get; set; }

    public List<Seccion> Secciones { get; private set; } = [];
    public bool EsNuevo => string.IsNullOrEmpty(Id);

    public async Task<IActionResult> OnGetAsync()
    {
        await CargarSeccionesAsync();
        if (EsNuevo) return Page();
        var u = await db.Users.Include(x => x.Secciones).Include(x => x.Asignaciones).FirstOrDefaultAsync(x => x.Id == Id);
        if (u == null) return NotFound();
        NombreUsuario = u.UserName!;
        AsignacionIds = u.Asignaciones.Select(a => a.Id).ToList();
        NombreCompleto = u.NombreCompleto;
        Activo = u.Activo;
        Perfil = (await usuarios.GetRolesAsync(u)).FirstOrDefault() ?? Perfiles.Consulta;
        SeccionIds = u.Secciones.Select(s => s.Id).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        await CargarSeccionesAsync();
        if (!Perfiles.Todos.Contains(Perfil)) ModelState.AddModelError(nameof(Perfil), "Perfil invalido.");
        if (EsNuevo && string.IsNullOrEmpty(Clave)) ModelState.AddModelError(nameof(Clave), "Un usuario nuevo necesita clave.");
        if (!ModelState.IsValid) return Page();

        Usuario? u;
        IdentityResult r;
        if (EsNuevo)
        {
            u = new Usuario { UserName = NombreUsuario.Trim(), NombreCompleto = NombreCompleto.Trim(), CreadoEn = DateTime.UtcNow };
            r = await usuarios.CreateAsync(u, Clave!);
        }
        else
        {
            u = await db.Users.Include(x => x.Secciones).FirstOrDefaultAsync(x => x.Id == Id);
            if (u == null) return NotFound();
            if (u.UserName == User.Identity?.Name && (!Activo || Perfil != Perfiles.Administrador))
            {
                ModelState.AddModelError("", "No podés quitarte a vos mismo el perfil de Administrador ni deshabilitarte.");
                return Page();
            }
            u.UserName = NombreUsuario.Trim();
            u.NombreCompleto = NombreCompleto.Trim();
            u.Activo = Activo;
            r = await usuarios.UpdateAsync(u);
            if (r.Succeeded && !string.IsNullOrEmpty(Clave))
            {
                var token = await usuarios.GeneratePasswordResetTokenAsync(u);
                r = await usuarios.ResetPasswordAsync(u, token, Clave);
                if (r.Succeeded) await auditoria.RegistrarAsync(AccionesAuditoria.Clave, $"Le puso una clave nueva a {u.UserName}.", "usuarios", u.Id);
            }
            if (r.Succeeded && !Activo) await usuarios.UpdateSecurityStampAsync(u); // cierra sus sesiones abiertas
        }
        if (!r.Succeeded)
        {
            foreach (var e in r.Errors) ModelState.AddModelError("", e.Description);
            return Page();
        }

        var actuales = await usuarios.GetRolesAsync(u);
        if (!actuales.SequenceEqual([Perfil]))
        {
            await usuarios.RemoveFromRolesAsync(u, actuales);
            await usuarios.AddToRoleAsync(u, Perfil);
        }
        // Las secciones solo importan para Encargado y Consulta.
        var elegidas = Perfiles.VeTodo(Perfil) ? [] : await db.Secciones.Where(s => SeccionIds.Contains(s.Id)).ToListAsync();
        // Las asignaciones solo importan para RRHH (el Administrador ve todo; Encargado y Consulta, sus sectores).
        var asignaciones = Perfil == Perfiles.Rrhh ? await db.Asignaciones.Where(a => AsignacionIds.Contains(a.Id)).ToListAsync() : [];
        var conSecciones = await db.Users.Include(x => x.Secciones).Include(x => x.Asignaciones).FirstAsync(x => x.Id == u.Id);
        var antes = string.Join(", ", conSecciones.Asignaciones.Select(a => a.Nombre).Order());
        conSecciones.Secciones.Clear();
        conSecciones.Secciones.AddRange(elegidas);
        conSecciones.Asignaciones.Clear();
        conSecciones.Asignaciones.AddRange(asignaciones);
        await db.SaveChangesAsync();
        var despues = string.Join(", ", asignaciones.Select(a => a.Nombre).Order());
        if (antes != despues)
            await auditoria.RegistrarAsync(AccionesAuditoria.Modificacion, $"Asignaciones de {u.UserName}: {(despues == "" ? "todas" : despues)} (antes {(antes == "" ? "todas" : antes)}).", "usuarios", u.Id);

        TempData["Mensaje"] = $"Usuario '{u.UserName}' guardado.";
        return RedirectToPage("Index");
    }

    private async Task CargarSeccionesAsync()
    {
        Secciones = await db.Secciones.AsNoTracking().Include(s => s.Asignacion).Where(s => !s.EsBaja).OrderBy(s => s.Descripcion).ToListAsync();
        Asignaciones = await db.Asignaciones.AsNoTracking().Where(a => a.Activa).OrderBy(a => a.Id).ToListAsync();
    }
}
