using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Usuarios;

public class IndexModel(AsistenciaContext db) : PageModel
{
    public sealed record Fila(Usuario Usuario, string Perfil);
    public List<Fila> Filas { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var perfiles = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id select new { ur.UserId, r.Name })
            .ToDictionaryAsync(x => x.UserId, x => x.Name ?? "");
        var usuarios = await db.Users.AsNoTracking().Include(u => u.Secciones).OrderBy(u => u.UserName).ToListAsync();
        Filas = usuarios.Select(u => new Fila(u, perfiles.GetValueOrDefault(u.Id, "(sin perfil)"))).ToList();
    }
}
