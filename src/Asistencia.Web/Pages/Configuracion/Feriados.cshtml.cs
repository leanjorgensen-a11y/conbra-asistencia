using System.ComponentModel.DataAnnotations;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>
/// Feriados: los propios y los de Cronos se pueden editar o quitar. Un feriado de Cronos editado o quitado
/// deja de sincronizarse (Cronos no lo vuelve a cargar); "restaurar" lo devuelve a Cronos.
/// </summary>
public class FeriadosModel(AsistenciaContext db, Alcance alcance) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Anio { get; set; }
    public List<Feriado> Feriados { get; private set; } = [];
    public List<int> Anios { get; private set; } = [];
    public List<Seccion> Secciones { get; private set; } = [];
    public string NombresSecciones(Feriado f) => f.Secciones.Count == 0 ? "Todos"
        : string.Join(", ", Secciones.Where(s => f.Secciones.Contains(s.Id)).Select(s => s.Descripcion));

    public sealed class Datos
    {
        [Required] public DateOnly Fecha { get; set; }
        [Required, StringLength(60)] public string Descripcion { get; set; } = "";
        public bool PagaFeriado { get; set; } = true;
        public bool PagaNormales { get; set; }
        /// <summary>Vacio = todos los sectores.</summary>
        public List<int> Secciones { get; set; } = [];
    }

    public async Task OnGetAsync()
    {
        Anio ??= DateTime.Today.Year;
        Anios = (await db.Feriados.Select(f => f.Fecha.Year).Distinct().ToListAsync())
            .Append(DateTime.Today.Year).Append(DateTime.Today.Year + 1).Distinct().OrderDescending().ToList();
        Feriados = await db.Feriados.AsNoTracking().Where(f => f.Fecha.Year == Anio).OrderBy(f => f.Fecha).ToListAsync();
        Secciones = await db.Secciones.AsNoTracking().Where(s => !s.EsBaja).OrderBy(s => s.Descripcion).ToListAsync();
    }

    public async Task<IActionResult> OnPostAgregarAsync([FromForm] Datos nuevo)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(nuevo.Descripcion))
            return Volver(nuevo.Fecha.Year, error: "Completá la fecha y el nombre del feriado.");
        var existente = await db.Feriados.FirstOrDefaultAsync(f => f.Fecha == nuevo.Fecha);
        if (existente is { Activo: true }) return Volver(nuevo.Fecha.Year, error: $"Ya hay un feriado cargado el {nuevo.Fecha:dd/MM/yyyy}.");
        var f = existente ?? db.Feriados.Add(new Feriado { Descripcion = "" }).Entity; // si se habia quitado ese dia, se reusa
        Aplicar(f, nuevo);
        await db.SaveChangesAsync();
        return Volver(nuevo.Fecha.Year, $"Listo: se agregó el feriado del {nuevo.Fecha:dd/MM/yyyy}.");
    }

    public async Task<IActionResult> OnPostEditarAsync(int id, [FromForm] Datos datos)
    {
        var f = await db.Feriados.FindAsync(id);
        if (f == null) return NotFound();
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(datos.Descripcion))
            return Volver(f.Fecha.Year, error: "Completá la fecha y el nombre del feriado.");
        if (await db.Feriados.AnyAsync(x => x.Id != id && x.Fecha == datos.Fecha))
            return Volver(f.Fecha.Year, error: $"Ya hay otro feriado (o uno quitado) el {datos.Fecha:dd/MM/yyyy}. Editá ese.");
        Aplicar(f, datos);
        await db.SaveChangesAsync();
        return Volver(datos.Fecha.Year, $"Listo: se guardó el feriado del {datos.Fecha:dd/MM/yyyy}.");
    }

    /// <summary>
    /// Trasladar un feriado para algunos sectores (se trabaja el feriado como dia comun y se toman otro dia, por ejemplo
    /// el sabado, para no cortar la produccion): esos sectores salen del feriado original y se les carga el feriado en el
    /// dia nuevo. Si ese dia ya es feriado para otros sectores, se suman.
    /// </summary>
    public async Task<IActionResult> OnPostTrasladarAsync(int id, DateOnly? nuevaFecha, [FromForm] List<int> secciones)
    {
        var f = await db.Feriados.FirstOrDefaultAsync(x => x.Id == id && x.Activo);
        if (f == null) return NotFound();
        if (nuevaFecha is not DateOnly destino || destino == f.Fecha) return Volver(f.Fecha.Year, error: "Elegí el día en que se toman el feriado.");
        var todas = await db.Secciones.Where(s => !s.EsBaja).Select(s => s.Id).ToListAsync();
        var aplica = f.Secciones.Count == 0 ? todas : f.Secciones;
        var mover = secciones.Where(aplica.Contains).Distinct().ToList();
        if (mover.Count == 0) return Volver(f.Fecha.Year, error: "Marcá los sectores que se toman el feriado otro día.");
        var quedan = aplica.Except(mover).Order().ToList();
        if (quedan.Count == 0) { f.Fecha = destino; }                         // todos: se mueve el feriado entero
        else
        {
            f.Secciones = quedan;
            var otro = await db.Feriados.FirstOrDefaultAsync(x => x.Fecha == destino);
            if (otro is { Activo: true } && otro.Secciones.Count == 0)
                return Volver(f.Fecha.Year, error: $"El {destino:dd/MM/yyyy} ya es feriado para todos.");
            otro ??= db.Feriados.Add(new Feriado { Fecha = destino, Descripcion = "" }).Entity;
            var nombre = $"{f.Descripcion} (trasladado del {f.Fecha:dd/MM})";
            otro.Descripcion = nombre.Length > 60 ? nombre[..60] : nombre;
            otro.PagaFeriado = f.PagaFeriado; otro.PagaNormales = f.PagaNormales;
            otro.Secciones = (otro.Activo && otro.Id != 0 ? otro.Secciones : []).Union(mover).Order().ToList();
            otro.Activo = true; otro.SincronizaCronos = false;
            otro.ModificadoPor = alcance.NombreUsuario; otro.ModificadoEn = DateTime.UtcNow;
        }
        f.SincronizaCronos = false; f.ModificadoPor = alcance.NombreUsuario; f.ModificadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var nombres = await db.Secciones.Where(s => mover.Contains(s.Id)).Select(s => s.Descripcion).ToListAsync();
        return Volver(f.Fecha.Year, $"Listo: para {string.Join(", ", nombres)} el feriado pasa al {destino:dd/MM/yyyy}. El día original se calcula como un día común para esos sectores.");
    }

    public async Task<IActionResult> OnPostQuitarAsync(int id)
    {
        var f = await db.Feriados.FindAsync(id);
        if (f == null) return NotFound();
        if (f.CronosId == null) db.Feriados.Remove(f);
        else
        {
            // De Cronos: queda guardado como quitado para que la sincronizacion no lo vuelva a cargar.
            f.Activo = false; f.SincronizaCronos = false;
            f.ModificadoPor = alcance.NombreUsuario; f.ModificadoEn = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        return Volver(f.Fecha.Year, $"Listo: el {f.Fecha:dd/MM/yyyy} ya no es feriado. Lo trabajado ese día se calcula como un día común.");
    }

    private void Aplicar(Feriado f, Datos d)
    {
        f.Fecha = d.Fecha;
        f.Descripcion = d.Descripcion.Trim();
        f.PagaFeriado = d.PagaFeriado;
        f.PagaNormales = d.PagaNormales;
        f.Secciones = d.Secciones.Distinct().Order().ToList();
        f.Activo = true;
        f.SincronizaCronos = false;
        f.ModificadoPor = alcance.NombreUsuario;
        f.ModificadoEn = DateTime.UtcNow;
    }

    private IActionResult Volver(int anio, string? mensaje = null, string? error = null)
    {
        if (mensaje != null) TempData["Mensaje"] = mensaje;
        if (error != null) TempData["Error"] = error;
        return RedirectToPage(new { Anio = anio });
    }
}
