using System.ComponentModel.DataAnnotations;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class MotivosModel(AsistenciaContext db) : PageModel
{
    public List<Justificacion> Motivos { get; private set; } = [];

    public sealed class Nuevo
    {
        [Required, StringLength(10)] public string Codigo { get; set; } = "";
        [Required, StringLength(60)] public string Descripcion { get; set; } = "";
        public bool PagaHoras { get; set; }
        [Range(1, 365)] public int? DiasQueCubre { get; set; }
        /// <summary>"dias" u "horas": en que se mide <see cref="DiasQueCubre"/>.</summary>
        public string? Unidad { get; set; }
        public bool PideComprobante { get; set; }
        public bool SalidaCuentaTrabajada { get; set; }
    }

    /// <summary>Vacaciones y suspensión los busca Asis por su nombre (las cargan Vacaciones y Sanciones): no se renombran.</summary>
    public static bool EsFijo(Justificacion j) => j.Descripcion is "VACACIONES" or Servicios.Sanciones.JustificacionDescripcion;

    public async Task OnGetAsync() =>
        Motivos = await db.Justificaciones.AsNoTracking().OrderBy(j => j.Descripcion).ToListAsync();

    public async Task<IActionResult> OnPostAgregarAsync([FromForm] Nuevo nuevo)
    {
        var codigo = nuevo.Codigo.Trim().ToUpperInvariant();
        bool enHoras = nuevo.Unidad == "horas";
        if (!ModelState.IsValid || codigo.Length == 0 || string.IsNullOrWhiteSpace(nuevo.Descripcion))
            TempData["Error"] = "Completá el código y el nombre del motivo.";
        else if (enHoras && nuevo.DiasQueCubre is > 24)
            TempData["Error"] = "Las horas que cubre tienen que estar entre 1 y 24.";
        else if (await db.Justificaciones.AnyAsync(j => j.Codigo == codigo))
            TempData["Error"] = $"Ya existe un motivo con el código {codigo}.";
        else
        {
            db.Justificaciones.Add(new Justificacion
            {
                Codigo = codigo, Descripcion = nuevo.Descripcion.Trim().ToUpperInvariant(), PagaHoras = nuevo.PagaHoras,
                DiasQueCubre = enHoras ? null : nuevo.DiasQueCubre, HorasQueCubre = enHoras ? nuevo.DiasQueCubre : null, PideComprobante = nuevo.PideComprobante,
                SalidaCuentaTrabajada = nuevo.SalidaCuentaTrabajada,
            });
            await db.SaveChangesAsync();
            TempData["Mensaje"] = $"Listo: se agregó el motivo {codigo}.";
        }
        return RedirectToPage();
    }

    /// <summary>
    /// Que hace cada motivo al cargarlo: cuantos dias (o, en una salida, cuantas horas) cubre y si pide el comprobante. Vale
    /// tambien para los de Cronos (son datos propios de este sistema: la sincronizacion no los toca).
    /// </summary>
    public async Task<IActionResult> OnPostAccionAsync(int id, string? codigo, string? descripcion, bool pagaHoras, int? cubre, string? unidad, bool pideComprobante, bool salidaTrabajada)
    {
        var j = await db.Justificaciones.FindAsync(id);
        if (j == null) return NotFound();
        bool enHoras = unidad == "horas";
        codigo = codigo?.Trim().ToUpperInvariant();
        descripcion = descripcion?.Trim().ToUpperInvariant();
        if (cubre is < 1 || cubre > (enHoras ? 24 : 365))
        {
            TempData["Error"] = enHoras ? "Las horas que cubre tienen que estar entre 1 y 24 (o vacío)." : "Los días que cubre tienen que estar entre 1 y 365 (o vacío).";
            return RedirectToPage();
        }
        if (!EsFijo(j))
        {
            if (string.IsNullOrEmpty(codigo) || codigo.Length > 10 || string.IsNullOrEmpty(descripcion) || descripcion.Length > 60)
            {
                TempData["Error"] = "Completá el código (hasta 10 letras) y el nombre (hasta 60).";
                return RedirectToPage();
            }
            if (await db.Justificaciones.AnyAsync(x => x.Id != id && x.Codigo == codigo))
            {
                TempData["Error"] = $"Ya existe otro motivo con el código {codigo}.";
                return RedirectToPage();
            }
            j.Codigo = codigo;
            j.Descripcion = descripcion;
        }
        j.PagaHoras = pagaHoras;
        j.DiasQueCubre = enHoras ? null : cubre;
        j.HorasQueCubre = enHoras ? cubre : null;
        j.PideComprobante = pideComprobante;
        j.SalidaCuentaTrabajada = salidaTrabajada;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: {j.Descripcion} ({j.Codigo}) " + (pagaHoras ? "paga las horas, " : "no paga las horas, ")
            + (cubre is not int d ? "se carga con desde y hasta"
                : enHoras ? $"cubre hasta {d} {(d == 1 ? "hora" : "horas")} de una salida"
                : $"cubre {d} {(d == 1 ? "día" : "días")}")
            + (pideComprobante ? " y pide el comprobante" : "")
            + (salidaTrabajada ? "; la salida cuenta como trabajada." : ".");
        return RedirectToPage();
    }
}
