using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages;

public class DiaModel(AsistenciaContext db, Alcance alcance, EstadoDia estado, IAuthorizationService autorizacion) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? Fecha { get; set; }
    [BindProperty(SupportsGet = true)] public int? Seccion { get; set; }
    /// <summary>null = todos; "revisar" = los que requieren atencion; o el nombre de un estado.</summary>
    [BindProperty(SupportsGet = true)] public string? Filtro { get; set; }
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    /// <summary>Solo los que estan con ese motivo (ART, duelo...): lo usa la lista "Novedades de hoy" del inicio.</summary>
    [BindProperty(SupportsGet = true)] public string? Motivo { get; set; }

    public List<Seccion> Secciones { get; private set; } = [];
    public List<FilaDia> Filas { get; private set; } = [];
    public List<FilaDia> Todas { get; private set; } = [];
    public List<Justificacion> Justificaciones { get; private set; } = [];
    public bool PuedeCorregir { get; private set; }
    public bool PuedeNovedades { get; private set; }
    public int NoFichan { get; private set; }
    public string FiltroGlobal { get; private set; } = "";

    public async Task OnGetAsync()
    {
        Fecha ??= DateOnly.FromDateTime(DateTime.Today);
        PuedeCorregir = (await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded;
        PuedeNovedades = (await autorizacion.AuthorizeAsync(User, Politicas.CargarNovedades)).Succeeded;
        if (PuedeCorregir || PuedeNovedades)
            Justificaciones = await db.Justificaciones.AsNoTracking().OrderBy(j => j.Descripcion).ToListAsync();
        Secciones = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        var q = (await alcance.EmpleadosAsync()).Include(e => e.Seccion).Where(e => e.Activo);
        if (Seccion != null) q = q.Where(e => e.SeccionId == Seccion);
        if (!string.IsNullOrWhiteSpace(Buscar))
            q = q.Where(e => EF.Functions.ILike(e.Apellido + " " + e.Nombre + " " + e.Legajo, "%" + Buscar.Trim() + "%"));
        var empleados = await q.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).ToListAsync();

        Todas = await estado.ArmarAsync(empleados, Fecha.Value, Fecha.Value);
        NoFichan = empleados.Count(e => e.NoFicha);
        FiltroGlobal = (await alcance.FiltroAsync()).Nombre;
        Filas = Filtro switch
        {
            null or "" => Todas,
            "revisar" => Todas.Where(f => f.EsProblema).ToList(),
            _ when Estados(Filtro) is { Count: > 0 } es => Todas.Where(f => es.Contains(f.Estado)).ToList(),
            _ => Todas,
        };
        if (!string.IsNullOrWhiteSpace(Motivo))
            Filas = Filas.Where(f => f.Estado is TipoEstado.Justificado or TipoEstado.FichoConNovedad
                && string.Equals(f.Justificacion, Motivo, StringComparison.OrdinalIgnoreCase)).ToList();
        // Los que todavia no ficharon: arriba los de hora fija (seguro que faltan), despues por su hora habitual.
        if (Filtro == nameof(TipoEstado.TodaviaNo)) Filas = Filas.OrderBy(f => f.Prioridad).ToList();
    }

    /// <summary>Uno o varios estados separados por coma (los informes enlazan, por ejemplo, "Feriado,Franco").</summary>
    private static HashSet<TipoEstado> Estados(string filtro) =>
        filtro.Split(',', StringSplitOptions.TrimEntries).Select(x => Enum.TryParse<TipoEstado>(x, out var e) ? e : (TipoEstado?)null)
            .OfType<TipoEstado>().ToHashSet();

    public string Enlace(string? filtro) =>
        Url.Page("/Dia", new { Fecha = Fecha!.Value.ToString("yyyy-MM-dd"), Seccion, Filtro = filtro, Buscar })!;
}
