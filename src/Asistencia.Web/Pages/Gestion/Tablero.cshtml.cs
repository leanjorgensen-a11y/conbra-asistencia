using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Gestion;

/// <summary>
/// Tablero de relojes: cuales responden y cuales estan caidos, segun el ping que hace el Conector cada minuto
/// (ServicioPingRelojes), mas el resultado de la ultima descarga. Se actualiza solo.
/// </summary>
public class TableroModel(AsistenciaContext db, ConfiguracionSistema configuracion) : PageModel
{
    public sealed record Fila(Reloj Reloj, string? Asignacion, string Estado, int Caidas7, double Disponible7);
    public List<Fila> Relojes { get; private set; } = [];
    public List<(int Id, string Nombre)> Asignaciones { get; private set; } = [];
    [BindProperty(SupportsGet = true)] public int? Asignacion { get; set; }
    [BindProperty(SupportsGet = true)] public string? Ver { get; set; }
    public int Funcionan { get; private set; }
    public int Problemas { get; private set; }
    public int Caidos { get; private set; }
    public int SinMedir { get; private set; }
    public DateTime? Medido { get; private set; }
    public DateTime Ahora { get; private set; }
    /// <summary>Desde cuando se cuenta la disponibilidad (7 dias, o desde que se empezo a medir).</summary>
    public DateTime MedidoDesde { get; private set; }

    public async Task OnGetAsync()
    {
        Ahora = DateTime.Now;
        var horas = (await configuracion.ObtenerAsync()).HorasRelojSinDatos;
        Asignaciones = (await db.Asignaciones.AsNoTracking().Where(a => a.Activa).OrderBy(a => a.Id).ToListAsync())
            .Select(a => (a.Id, a.Nombre)).ToList();
        var relojes = await db.Relojes.AsNoTracking().Include(r => r.Asignacion).Where(r => r.Activo)
            .Where(r => Asignacion == null || r.AsignacionId == Asignacion).ToListAsync();
        var semana = Ahora.AddDays(-7);
        var ids = relojes.Select(r => r.Id).ToList();
        var caidas = (await db.RelojCaidas.AsNoTracking().Where(c => ids.Contains(c.RelojId) && (c.Hasta == null || c.Hasta > semana)).ToListAsync())
            .ToLookup(c => c.RelojId);
        // La disponibilidad se cuenta desde que se empezo a medir (la primera caida o el primer estado anotado), no 7 dias
        // enteros: si se mide desde hoy, no se inventan dias arriba.
        var primeraCaida = await db.RelojCaidas.AsNoTracking().MinAsync(c => (DateTime?)c.Desde);
        var primerEstado = await db.Relojes.AsNoTracking().MinAsync(r => r.RespondeDesde);
        var primera = new[] { primeraCaida, primerEstado }.Where(d => d != null).Min() ?? Ahora;
        var inicio = primera > semana ? primera : semana;
        MedidoDesde = inicio;
        var todas = relojes.Select(r =>
        {
            double total = (Ahora - inicio).TotalMinutes;
            double caido = EstadoRed.MinutosCaido(caidas[r.Id], inicio, Ahora);
            return new Fila(r, r.Asignacion?.Nombre, EstadoRed.Clasificar(r, Ahora, horas), caidas[r.Id].Count(), total <= 1 ? 1 : Math.Clamp(1 - caido / total, 0, 1));
        }).ToList();
        Funcionan = todas.Count(f => f.Estado == EstadoRed.Funciona);
        Problemas = todas.Count(f => f.Estado == EstadoRed.Problema);
        Caidos = todas.Count(f => f.Estado == EstadoRed.Caido);
        SinMedir = todas.Count(f => f.Estado == EstadoRed.SinMedir);
        Medido = relojes.Max(r => r.PingEn);
        Relojes = todas
            .Where(f => string.IsNullOrEmpty(Ver) || f.Estado == Ver)
            .OrderBy(f => f.Estado switch { EstadoRed.Caido => 0, EstadoRed.Problema => 1, EstadoRed.SinMedir => 2, _ => 3 })
            .ThenBy(f => f.Estado == EstadoRed.Caido ? f.Reloj.RespondeDesde : null)
            .ThenBy(f => f.Reloj.Nombre).ToList();
    }
}
