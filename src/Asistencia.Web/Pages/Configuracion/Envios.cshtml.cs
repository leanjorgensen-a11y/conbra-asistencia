using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class EnviosModel(AsistenciaContext db, ConfiguracionSistema configuracion, Alcance alcance, IServiceProvider sp) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Nuevo { get; set; }
    [BindProperty(SupportsGet = true)] public int? Sector { get; set; }
    /// <summary>Envio que se esta editando (el formulario de arriba se completa con sus datos).</summary>
    [BindProperty(SupportsGet = true)] public int? Editar { get; set; }
    public InformeProgramado? Editado { get; private set; }
    public List<InformeProgramado> Envios { get; private set; } = [];
    /// <summary>Cada direccion con los envios que recibe.</summary>
    public List<(string Direccion, List<InformeProgramado> Envios)> Direcciones { get; private set; } = [];
    public List<CorreoEnviado> Historial { get; private set; } = [];
    public List<Seccion> Sectores { get; private set; } = [];
    public bool CorreoConfigurado { get; private set; }

    public sealed class Formulario
    {
        public string Informe { get; set; } = "resumen";
        public string Frecuencia { get; set; } = Datos.Entidades.Frecuencia.Diaria;
        public TimeOnly Hora { get; set; } = new(7, 0);
        public int DiaSemana { get; set; } = 1;
        public int DiaMes { get; set; } = 1;
        public string Destinatarios { get; set; } = "";
        public int? SectorId { get; set; }
    }

    public static string Describir(InformeProgramado p)
    {
        string[] dias = ["", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo"];
        if (GeneradorInformes.Buscar(p.Informe) is { SinPeriodo: true })
            return (p.Frecuencia switch
            {
                Frecuencia.Semanal => $"Cada {dias[p.DiaSemana ?? 1]}",
                Frecuencia.Mensual => $"El día {p.DiaMes ?? 1} de cada mes",
                _ => "Todos los días",
            }) + $", con la situación de ese día, a las {p.Hora:HH\\:mm}";
        var cuando = p.Frecuencia switch
        {
            Frecuencia.Semanal => $"Cada {dias[p.DiaSemana ?? 1]}, con la semana anterior",
            Frecuencia.Mensual when GeneradorInformes.Buscar(p.Informe) is { Liquidacion: true }
                => $"El día {p.DiaMes ?? 1} de cada mes, con el último período de liquidación cerrado",
            Frecuencia.Mensual => $"El día {p.DiaMes ?? 1} de cada mes, con el mes anterior",
            _ => "Todos los días, con el día anterior",
        };
        return $"{cuando}, a las {p.Hora:HH\\:mm}";
    }

    public async Task OnGetAsync()
    {
        CorreoConfigurado = (await configuracion.ObtenerAsync()).CorreoConfigurado;
        Envios = await db.InformesProgramados.AsNoTracking().Include(p => p.Seccion).OrderBy(p => p.Informe).ThenBy(p => p.Id).ToListAsync();
        Sectores = await db.Secciones.AsNoTracking().Where(s => !s.EsBaja).OrderBy(s => s.Descripcion).ToListAsync();
        Editado = Envios.FirstOrDefault(p => p.Id == Editar);
        Direcciones = Envios.SelectMany(p => Correo.Direcciones(p.Destinatarios).Select(d => (Direccion: d.ToLowerInvariant(), Envio: p)))
            .GroupBy(x => x.Direccion).OrderBy(g => g.Key).Select(g => (g.Key, g.Select(x => x.Envio).Distinct().ToList())).ToList();
        Historial = await db.CorreosEnviados.AsNoTracking().Include(c => c.InformeProgramado)
            .OrderByDescending(c => c.EnviadoEn).Take(100).ToListAsync();
    }

    /// <summary>Proxima vez que sale (null si esta en pausa).</summary>
    public static DateTime? Proximo(InformeProgramado p) =>
        p.Activo ? p.ProximoEnvio(p.UltimoEnvioEn ?? p.CreadoEn.ToLocalTime()) : null;

    private static string? Validar(Formulario f, List<string> destinos) =>
        GeneradorInformes.Buscar(f.Informe) == null ? "Elegí un informe."
        : destinos.Count == 0 ? "Escribí al menos una dirección de correo válida."
        : f.Frecuencia is not (Frecuencia.Diaria or Frecuencia.Semanal or Frecuencia.Mensual) ? "Frecuencia inválida."
        : string.Join(", ", destinos).Length > 500 ? "Son demasiadas direcciones para un solo envío: dividilo en dos."
        : null;

    private static void Aplicar(InformeProgramado p, Formulario f, List<string> destinos)
    {
        p.Informe = f.Informe; p.Frecuencia = f.Frecuencia; p.Hora = f.Hora;
        p.DiaSemana = f.Frecuencia == Frecuencia.Semanal ? Math.Clamp(f.DiaSemana, 1, 7) : null;
        p.DiaMes = f.Frecuencia == Frecuencia.Mensual ? Math.Clamp(f.DiaMes, 1, 28) : null;
        p.Destinatarios = string.Join(", ", destinos); p.SeccionId = f.SectorId;
    }

    public async Task<IActionResult> OnPostAgregarAsync([FromForm] Formulario f)
    {
        var destinos = Correo.Direcciones(f.Destinatarios);
        if (Validar(f, destinos) is string error) TempData["Error"] = error;
        else
        {
            var p = new InformeProgramado
            {
                Informe = f.Informe, Frecuencia = f.Frecuencia, Destinatarios = "", CreadoPor = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow,
            };
            Aplicar(p, f, destinos);
            db.InformesProgramados.Add(p);
            await db.SaveChangesAsync();
            TempData["Mensaje"] = "Listo: el informe se va a enviar automáticamente.";
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostGuardarAsync(int id, [FromForm] Formulario f)
    {
        var p = await db.InformesProgramados.FindAsync(id);
        if (p == null) { TempData["Error"] = "Ese envío ya no existe."; return RedirectToPage(); }
        var destinos = Correo.Direcciones(f.Destinatarios);
        if (Validar(f, destinos) is string error) { TempData["Error"] = error; return RedirectToPage(new { editar = id }); }
        Aplicar(p, f, destinos);
        await db.SaveChangesAsync();
        TempData["Mensaje"] = "Listo: se guardaron los cambios del envío.";
        return RedirectToPage();
    }

    /// <summary>Reemplaza una direccion en todos los envios (por ejemplo, si una persona cambio de mail).</summary>
    public async Task<IActionResult> OnPostCambiarDireccionAsync(string direccion, string nueva)
    {
        var destino = Correo.Direcciones(nueva ?? "");
        if (destino.Count != 1) { TempData["Error"] = "Escribí una sola dirección de correo válida."; return RedirectToPage(); }
        int n = await ReemplazarAsync(direccion, destino[0]);
        if (n >= 0) TempData["Mensaje"] = $"Listo: {direccion} se cambió por {destino[0]} en {n} {(n == 1 ? "envío" : "envíos")}.";
        return RedirectToPage();
    }

    /// <summary>Saca una direccion de todos los envios. Si es la unica de un envio, no la saca: hay que eliminar el envio.</summary>
    public async Task<IActionResult> OnPostQuitarDireccionAsync(string direccion)
    {
        int n = await ReemplazarAsync(direccion, null);
        if (n >= 0) TempData["Mensaje"] = $"Listo: {direccion} ya no recibe {(n == 1 ? "ese envío" : $"esos {n} envíos")}.";
        return RedirectToPage();
    }

    private async Task<int> ReemplazarAsync(string direccion, string? nueva)
    {
        var todos = await db.InformesProgramados.ToListAsync();
        var afectados = todos.Where(p => Correo.Direcciones(p.Destinatarios).Contains(direccion, StringComparer.OrdinalIgnoreCase)).ToList();
        foreach (var p in afectados)
        {
            var lista = Correo.Direcciones(p.Destinatarios).Where(d => !d.Equals(direccion, StringComparison.OrdinalIgnoreCase)).ToList();
            if (nueva != null) lista.Add(nueva);
            lista = lista.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (lista.Count == 0)
            {
                TempData["Error"] = $"{direccion} es la única dirección de «{GeneradorInformes.Buscar(p.Informe)?.Titulo ?? p.Informe}». Si ya no hace falta, eliminá ese envío.";
                return -1;
            }
            p.Destinatarios = string.Join(", ", lista);
        }
        await db.SaveChangesAsync();
        return afectados.Count;
    }

    public async Task<IActionResult> OnPostQuitarAsync(int id)
    {
        var p = await db.InformesProgramados.FindAsync(id);
        if (p != null) { db.InformesProgramados.Remove(p); await db.SaveChangesAsync(); TempData["Mensaje"] = "Listo: se eliminó el envío."; }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostPausarAsync(int id)
    {
        var p = await db.InformesProgramados.FindAsync(id);
        if (p != null) { p.Activo = !p.Activo; await db.SaveChangesAsync(); TempData["Mensaje"] = p.Activo ? "Listo: el envío se reanudó." : "Listo: el envío quedó en pausa."; }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostEnviarAhoraAsync(int id)
    {
        var p = await db.InformesProgramados.FindAsync(id);
        if (p == null) return RedirectToPage();
        var ultimo = p.UltimoEnvioEn;
        bool ok = await EnvioInformes.EnviarAsync(sp, p, HttpContext.RequestAborted, manual: true);
        // Un envio manual no cambia la programacion.
        p.UltimoEnvioEn = ultimo ?? p.UltimoEnvioEn;
        await db.SaveChangesAsync();
        if (ok) TempData["Mensaje"] = "Listo: " + p.UltimoResultado; else TempData["Error"] = "No se pudo enviar: " + p.UltimoResultado;
        return RedirectToPage();
    }
}
