using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>
/// Feriado trabajado y compensado, por persona: quien trabajo el feriado como dia comun se toma otro dia (por ejemplo el
/// sabado siguiente). Lista a los que ficharon ese feriado para marcarlos, y a los ya compensados para quitarlos.
/// </summary>
public class FeriadoCompensarModel(AsistenciaContext db, Alcance alcance) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public Feriado Feriado { get; private set; } = null!;
    public sealed record Candidato(Empleado Empleado, string Fichadas, FeriadoCompensado? Compensado);
    public List<Candidato> Candidatos { get; private set; } = [];
    public DateOnly CompensaSugerido { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var f = await db.Feriados.AsNoTracking().FirstOrDefaultAsync(x => x.Id == Id);
        if (f == null) return NotFound();
        Feriado = f;
        // Por defecto, el sabado siguiente (o el de la misma semana si el feriado es antes del sabado).
        CompensaSugerido = f.Fecha.AddDays(((int)DayOfWeek.Saturday - (int)f.Fecha.DayOfWeek + 7) % 7 is 0 ? 7 : ((int)DayOfWeek.Saturday - (int)f.Fecha.DayOfWeek + 7) % 7);
        var inicio = f.Fecha.ToDateTime(TimeOnly.MinValue).AddHours(-3); // el turno noche que entra la vispera
        var fin = f.Fecha.ToDateTime(TimeOnly.MinValue).AddDays(1);
        var fichadas = await db.FichadasEfectivas.AsNoTracking().Where(x => x.FechaHora >= inicio && x.FechaHora < fin)
            .Select(x => new { x.EmpleadoId, x.FechaHora }).ToListAsync();
        var compensados = await db.FeriadosCompensados.AsNoTracking().Where(c => c.Fecha == f.Fecha).ToDictionaryAsync(c => c.EmpleadoId);
        var ids = fichadas.Select(x => x.EmpleadoId).Concat(compensados.Keys).Distinct().ToList();
        var empleados = await (await alcance.PermitidosAsync()).AsNoTracking().Include(e => e.Seccion).Where(e => ids.Contains(e.Id)).ToListAsync();
        Candidatos = empleados
            .Where(e => f.AplicaA(e.SeccionId) || compensados.ContainsKey(e.Id))
            .Select(e => new Candidato(e,
                string.Join(" ", fichadas.Where(x => x.EmpleadoId == e.Id).OrderBy(x => x.FechaHora).Select(x => x.FechaHora.ToString("HH:mm"))),
                compensados.GetValueOrDefault(e.Id)))
            .OrderBy(c => c.Empleado.Seccion?.Descripcion).ThenBy(c => c.Empleado.Apellido).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(DateOnly? compensa, [FromForm] List<int> empleados)
    {
        var f = await db.Feriados.AsNoTracking().FirstOrDefaultAsync(x => x.Id == Id);
        if (f == null) return NotFound();
        if (compensa is not DateOnly dia || dia == f.Fecha) { TempData["Error"] = "Elegí el día que se toman a cambio."; return RedirectToPage(new { Id }); }
        var validos = await (await alcance.PermitidosAsync()).Where(e => empleados.Contains(e.Id)).Select(e => e.Id).ToListAsync();
        if (validos.Count == 0) { TempData["Error"] = "Marcá al menos una persona."; return RedirectToPage(new { Id }); }
        var existentes = await db.FeriadosCompensados.Where(c => c.Fecha == f.Fecha && validos.Contains(c.EmpleadoId)).ToDictionaryAsync(c => c.EmpleadoId);
        foreach (var e in validos)
        {
            if (!existentes.TryGetValue(e, out var c))
                db.FeriadosCompensados.Add(c = new FeriadoCompensado { EmpleadoId = e, Fecha = f.Fecha, Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow });
            c.Compensa = dia; c.Usuario = alcance.NombreUsuario; c.CreadoEn = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: {validos.Count} {(validos.Count == 1 ? "persona trabajó" : "personas trabajaron")} el feriado del {f.Fecha:dd/MM} como día común y {(validos.Count == 1 ? "se toma" : "se toman")} el {dia:dd/MM/yyyy}.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostQuitarAsync(int compensado)
    {
        var c = await db.FeriadosCompensados.FirstOrDefaultAsync(x => x.Id == compensado);
        if (c != null) { db.FeriadosCompensados.Remove(c); await db.SaveChangesAsync(); }
        TempData["Mensaje"] = "Listo: vuelve a tener el feriado ese día.";
        return RedirectToPage(new { Id });
    }
}
