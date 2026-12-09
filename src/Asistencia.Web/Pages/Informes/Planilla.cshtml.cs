using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Informes;

/// <summary>Planilla por legajo: una hoja por persona para imprimir (reemplaza "Totales por periodo" de Cronos).</summary>
public class PlanillaModel(GeneradorInformes generador, Alcance alcance, Asistencia.Datos.ConfiguracionSistema configuracion, Asistencia.Datos.AsistenciaContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? Desde { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Hasta { get; set; }
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }

    public List<Seccion> Sectores { get; private set; } = [];
    public Planilla? Datos { get; private set; }
    /// <summary>Dia en que empieza el periodo de liquidacion (Configuracion), para los atajos.</summary>
    public int InicioPeriodo { get; private set; } = 28;

    public async Task OnGetAsync()
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        InicioPeriodo = await GeneradorInformes.InicioPeriodoAsync(db, (await configuracion.ObtenerAsync()).InicioPeriodoLiquidacion, (await alcance.FiltroAsync()).Id);
        if (Desde == null && Hasta == null) (Desde, Hasta) = GeneradorInformes.UltimoPeriodoLiquidacion(hoy, InicioPeriodo);
        Desde ??= new DateOnly(hoy.Year, hoy.Month, 1);
        Hasta ??= hoy;
        if (Hasta < Desde) (Desde, Hasta) = (Hasta, Desde);
        if (Hasta!.Value.DayNumber - Desde!.Value.DayNumber > 62) Hasta = Desde.Value.AddDays(62); // hasta 2 meses por planilla
        Sectores = await (await alcance.SeccionesAsync()).OrderBy(s => s.Descripcion).ToListAsync();
        if (Sector != null && Sectores.All(s => s.Id != Sector)) Sector = null;
        // Sin sector ni busqueda no se arma: serian cientos de hojas.
        if (Sector == null && string.IsNullOrWhiteSpace(Buscar)) return;
        Datos = await generador.PlanillaAsync(new ParametrosInforme(Desde.Value, Hasta.Value, Sector), await alcance.EmpleadosAsync(), Buscar);
    }
}
