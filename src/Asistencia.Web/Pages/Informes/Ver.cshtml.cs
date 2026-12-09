using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Informes;

public class VerModel(AsistenciaContext db, GeneradorInformes generador, Alcance alcance, IAuthorizationService autorizacion, ConfiguracionSistema configuracion) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Informe { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Desde { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Hasta { get; set; }
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }
    /// <summary>"altas", "bajas" o vacio (ambas), en el informe de altas y bajas.</summary>
    [BindProperty(SupportsGet = true)] public string? Movimiento { get; set; }

    public DefinicionInforme Definicion { get; private set; } = null!;
    public TablaInforme Tabla { get; private set; } = null!;
    public List<Seccion> Sectores { get; private set; } = [];
    public List<Justificacion> Justificaciones { get; private set; } = [];
    public bool PuedeCorregir { get; private set; }
    public bool PuedeNovedades { get; private set; }
    /// <summary>Dia en que empieza el periodo de liquidacion (Configuracion), para los atajos.</summary>
    public int InicioPeriodo { get; private set; } = 28;

    /// <summary>Se puede resolver la fila desde el informe: falta fichada si corrige, ausencia si carga novedades.</summary>
    public bool PuedeResolver(ResolverFila? r) => r != null && (r.Pestana == "fichada" ? PuedeCorregir : PuedeNovedades);

    private async Task<bool> PrepararAsync()
    {
        var def = GeneradorInformes.Buscar(Informe);
        if (def == null) return false;
        Definicion = def;
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        // El de la asignacion elegida arriba (Sucursales liquida por mes calendario), o el general.
        InicioPeriodo = await GeneradorInformes.InicioPeriodoAsync(db, (await configuracion.ObtenerAsync()).InicioPeriodoLiquidacion, (await alcance.FiltroAsync()).Id);
        if (def.PorDefectoAyer) { Desde ??= hoy.AddDays(-1); Hasta ??= Desde; }
        else if (def.Liquidacion && Desde == null && Hasta == null) (Desde, Hasta) = GeneradorInformes.UltimoPeriodoLiquidacion(hoy, InicioPeriodo);
        else if (def.Calendario) { Desde ??= new DateOnly(hoy.Year, hoy.Month, 1); Hasta ??= Desde.Value.AddMonths(1).AddDays(-1); }
        else { Desde ??= new DateOnly(hoy.Year, hoy.Month, 1); Hasta ??= hoy; }
        if (Hasta < Desde) (Desde, Hasta) = (Hasta, Desde);
        int maxDias = def.Calendario ? 366 : 92; // hasta 3 meses por consulta (un año en los de calendario)
        if (Hasta!.Value.DayNumber - Desde!.Value.DayNumber > maxDias) Desde = Hasta.Value.AddDays(-maxDias);
        Sectores = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        if (Sector != null && Sectores.All(s => s.Id != Sector)) Sector = null;
        if (!def.Liquidacion) Buscar = null; // el filtro por persona, solo en los de liquidacion
        if (!def.Movimientos || Movimiento is not ("altas" or "bajas")) Movimiento = null;
        Tabla = await generador.GenerarAsync(def, new ParametrosInforme(Desde.Value, Hasta.Value, Sector, Buscar, Movimiento), await alcance.EmpleadosAsync());
        return true;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await PrepararAsync()) return RedirectToPage("Index");
        PuedeCorregir = (await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded;
        PuedeNovedades = (await autorizacion.AuthorizeAsync(User, Politicas.CargarNovedades)).Succeeded;
        if (Tabla.Resolver.Any(PuedeResolver))
            Justificaciones = await db.Justificaciones.AsNoTracking().OrderBy(j => j.Descripcion).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        if (!await PrepararAsync()) return RedirectToPage("Index");
        var nombre = $"{Definicion.Titulo} {Desde:yyyy-MM-dd} a {Hasta:yyyy-MM-dd}.csv";
        return File(Tabla.Csv(), "text/csv; charset=utf-8", nombre);
    }
}
