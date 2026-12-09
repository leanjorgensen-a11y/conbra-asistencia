using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Vacaciones;

/// <summary>Vacaciones: saldo de cada persona y la acreditacion anual.</summary>
public class IndexModel(AsistenciaContext db, Alcance alcance, Servicios.Vacaciones vacaciones, IAuthorizationService autorizacion,
    SignInManager<Usuario> ingreso, UserManager<Usuario> usuarios, ILogger<IndexModel> logger) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }

    public sealed record Fila(Empleado Empleado, int? Disponible, int? Antiguedad, VacacionPeriodo? UltimaToma);
    public List<Fila> Filas { get; private set; } = [];
    public List<Seccion> Sectores { get; private set; } = [];
    public bool EsAdmin { get; private set; }
    public int AnioSugerido { get; private set; }
    public int SinIngreso { get; private set; }
    public bool HaySaldos { get; private set; }

    public async Task OnGetAsync()
    {
        EsAdmin = (await autorizacion.AuthorizeAsync(User, Politicas.Administrar)).Succeeded;
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        AnioSugerido = hoy < new DateOnly(hoy.Year, 10, 1) ? hoy.Year - 1 : hoy.Year; // la acreditacion es el 1/10
        Sectores = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        var q = (await alcance.EmpleadosAsync()).Include(e => e.Seccion).Where(e => e.Activo);
        if (Sector != null) q = q.Where(e => e.SeccionId == Sector);
        if (!string.IsNullOrWhiteSpace(Buscar))
        {
            var b = Buscar.Trim();
            q = int.TryParse(b, out var n) ? q.Where(e => e.NumeroReloj == n || e.Legajo == n.ToString("D5"))
                : q.Where(e => EF.Functions.ILike(e.Apellido + " " + e.Nombre, "%" + b + "%"));
        }
        var empleados = await q.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).ToListAsync();
        var ids = empleados.Select(e => e.Id).ToList();
        var disponibles = await vacaciones.DisponibleTotalAsync(ids);
        var ultimas = (await db.VacacionPeriodos.AsNoTracking()
                .Where(p => ids.Contains(p.EmpleadoId) && p.AnuladoEn == null && p.Tipo == TipoPeriodoVacaciones.Toma).ToListAsync())
            .GroupBy(p => p.EmpleadoId).ToDictionary(g => g.Key, g => g.MaxBy(p => p.Desde));
        HaySaldos = await db.VacacionSaldos.AnyAsync();
        SinIngreso = empleados.Count(e => e.FechaIngreso == null);
        Filas = empleados.Select(e => new Fila(e, disponibles.TryGetValue(e.Id, out var d) ? d : null,
            (e.FechaReconocida ?? e.FechaIngreso) is DateOnly f ? CalculoVacaciones.AntiguedadAnios(f, hoy) : null,
            ultimas.GetValueOrDefault(e.Id))).ToList();
    }

    public async Task<IActionResult> OnPostAcreditarAsync(int anioHasta, string? clave)
    {
        if (!(await autorizacion.AuthorizeAsync(User, Politicas.Administrar)).Succeeded) return Forbid();
        // Acredita a toda la empresa: se confirma con la contraseña de quien la genera (cuenta para el bloqueo por intentos).
        var usuario = await usuarios.GetUserAsync(User);
        if (usuario == null) return Forbid();
        var control = string.IsNullOrEmpty(clave) ? null : await ingreso.CheckPasswordSignInAsync(usuario, clave, lockoutOnFailure: true);
        if (control?.Succeeded != true)
        {
            TempData["Error"] = control?.IsLockedOut == true ? "Demasiados intentos: el usuario quedó bloqueado unos minutos." : "La contraseña no es correcta: no se generó la acreditación.";
            return RedirectToPage();
        }
        if (anioHasta < 2000 || anioHasta > DateTime.Today.Year + 1) { TempData["Error"] = "Año inválido."; return RedirectToPage(); }
        var (saldos, personas, sinIngreso) = await vacaciones.GenerarAcreditacionAsync(anioHasta);
        logger.LogWarning("Acreditacion anual de vacaciones hasta {Anio} generada por {Usuario}: {Saldos} saldos a {Personas} personas.", anioHasta, usuario.UserName, saldos, personas);
        TempData["Mensaje"] = $"Listo: se acreditaron {saldos} saldos anuales a {personas} personas (hasta {anioHasta}). Los años ya acreditados no se tocan."
            + (sinIngreso > 0 ? $" {sinIngreso} personas activas no tienen fecha de ingreso y quedaron sin calcular." : "");
        return RedirectToPage();
    }
}
