using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Sistema;

/// <summary>
/// Estado del sistema (solo administradores): anomalias criticas y para revisar, respaldos de la base y cortes del servidor.
/// </summary>
public class IndexModel(AsistenciaContext db, EstadoSistema estado) : PageModel
{
    public List<EstadoSistema.Alerta> Alertas { get; private set; } = [];
    public List<Respaldo> Respaldos { get; private set; } = [];
    public List<CorteServidor> Cortes { get; private set; } = [];
    public Latido? Conector { get; private set; }
    /// <summary>Tiempo encendido en los ultimos 30 dias, segun los cortes registrados.</summary>
    public double Disponibilidad { get; private set; }

    public async Task OnGetAsync()
    {
        Alertas = await estado.AlertasAsync();
        Respaldos = await db.Respaldos.AsNoTracking().OrderByDescending(r => r.Fecha).Take(60).ToListAsync();
        var desde = DateTime.Now.AddDays(-90);
        Cortes = await db.CortesServidor.AsNoTracking().Where(c => c.Hasta >= desde).OrderByDescending(c => c.Desde).ToListAsync();
        Conector = await db.Latidos.AsNoTracking().FirstOrDefaultAsync(l => l.Servicio == "Conector");
        var mes = DateTime.Now.AddDays(-30);
        var apagado = Cortes.Where(c => c.Tipo != TipoCorte.Conector && c.Hasta > mes)
            .Sum(c => (c.Hasta - (c.Desde < mes ? mes : c.Desde)).TotalMinutes);
        Disponibilidad = 1 - apagado / TimeSpan.FromDays(30).TotalMinutes;
    }
}
