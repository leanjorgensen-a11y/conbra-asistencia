using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Gestion;

/// <summary>
/// Un reloj, para quien lo gestiona (Enrolador y administradores): sus datos sin poder cambiarlos, si responde, la ultima
/// descarga y la hora. Se puede probar la conexion (ping desde el servidor, ahora) y pedir que se ponga en hora.
/// La edicion completa sigue en Configuracion > Relojes (solo administradores).
/// </summary>
public class RelojModel(AsistenciaContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public Reloj Reloj { get; private set; } = null!;
    /// <summary>Resultado de "Probar conexion" (solo en esta respuesta).</summary>
    public (bool Ok, string Texto)? Prueba { get; private set; }
    /// <summary>Ultimas puestas en hora (historial desde el 18/11/2026).</summary>
    public List<RelojAjuste> Ajustes { get; private set; } = [];
    public List<RelojAjuste> Perdidas { get; private set; } = [];

    private async Task<bool> CargarAsync()
    {
        var r = await db.Relojes.AsNoTracking().Include(x => x.Asignacion).FirstOrDefaultAsync(x => x.Id == Id);
        if (r == null) return false;
        Reloj = r;
        Ajustes = await db.RelojAjustes.AsNoTracking().Where(a => a.RelojId == Id).OrderByDescending(a => a.En).Take(20).ToListAsync();
        Perdidas = PilaReloj.Perdidas(Ajustes, DateTime.Now);
        return true;
    }

    public async Task<IActionResult> OnGetAsync() => await CargarAsync() ? Page() : NotFound();

    /// <summary>Ping desde el servidor, ahora. No se conecta al reloj: un A300 atiende una sola conexion y cortaria una descarga.</summary>
    public async Task<IActionResult> OnPostProbarAsync()
    {
        if (!await CargarAsync()) return NotFound();
        Prueba = await PruebaRed.ProbarAsync(Reloj);
        return Page();
    }

    public async Task<IActionResult> OnPostPonerEnHoraAsync()
    {
        var r = await db.Relojes.FindAsync(Id);
        if (r == null) return NotFound();
        r.PuestaEnHoraPedida = true; // el conector lo pone en hora en el proximo minuto
        r.PuestaEnHoraMotivo = null;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: {r.Nombre} se pone en hora en el próximo minuto, con la hora del servidor.";
        return RedirectToPage(new { Id });
    }
}
