using System.ComponentModel.DataAnnotations;
using System.Net;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public class RelojEditarModel(AsistenciaContext db, Proteccion proteccion) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Id { get; set; }
    [BindProperty, Required(ErrorMessage = "Falta el nombre."), StringLength(100)] public string Nombre { get; set; } = "";
    [BindProperty] public string Tipo { get; set; } = TipoReloj.Hf19n;
    [BindProperty, Required(ErrorMessage = "Falta la dirección IP.")] public string Ip { get; set; } = "";
    [BindProperty, Range(1, 65535, ErrorMessage = "El puerto va de 1 a 65535.")] public int Puerto { get; set; } = 5005;
    [BindProperty, Range(1, 99999, ErrorMessage = "El número de equipo va de 1 a 99999.")] public int NumeroEquipo { get; set; } = 1;
    [BindProperty] public bool Activo { get; set; } = true;
    /// <summary>Asignacion del reloj: sus fichadas son de quienes estaban en ella ese dia. Null = de todas.</summary>
    [BindProperty] public int? AsignacionId { get; set; }
    public List<Asignacion> Asignaciones { get; private set; } = [];
    [BindProperty] public bool DescargaDirecta { get; set; }
    [BindProperty] public bool SoloRegistrosNuevos { get; set; }
    [BindProperty, Range(5, 1440)] public int IntervaloMinutos { get; set; } = 60;
    [BindProperty] public bool SoloEnFranja { get; set; }
    [BindProperty] public TimeOnly DescargaDesde { get; set; } = new(5, 0);
    [BindProperty] public TimeOnly DescargaHasta { get; set; } = new(23, 59);
    [BindProperty, RegularExpression("^[0-9]{0,10}$", ErrorMessage = "La clave del reloj es numérica.")] public string? Clave { get; set; }
    [BindProperty] public bool QuitarClave { get; set; }

    public Reloj? Reloj { get; private set; }
    /// <summary>Resultado de "Probar conexion" (solo en esta respuesta).</summary>
    public (bool Ok, string Texto)? Prueba { get; private set; }

    /// <summary>Ping desde el servidor, ahora; vale aunque el reloj no se descargue desde Asis.</summary>
    public async Task<IActionResult> OnPostProbarAsync()
    {
        ModelState.Clear(); // el formulario de datos no viene en este pedido
        var r = await OnGetAsync();
        if (Reloj == null) return r;
        Prueba = await Asistencia.Web.Servicios.PruebaRed.ProbarAsync(Reloj);
        return Page();
    }
    public bool EsNuevo => Id == null;
    public static readonly (int Minutos, string Texto)[] Intervalos =
        [(15, "Cada 15 minutos"), (30, "Cada 30 minutos"), (60, "Cada 1 hora"), (120, "Cada 2 horas"), (240, "Cada 4 horas"),
         (480, "Cada 8 horas"), (720, "Cada 12 horas"), (1440, "Una vez por día")];

    public async Task<IActionResult> OnGetAsync()
    {
        Asignaciones = await db.Asignaciones.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync();
        if (EsNuevo) return Page();
        Reloj = await db.Relojes.FindAsync(Id);
        if (Reloj == null) return NotFound();
        Nombre = Reloj.Nombre; Tipo = Reloj.Tipo; Ip = Reloj.Ip; Puerto = Reloj.Puerto ?? 5005; NumeroEquipo = Reloj.NumeroEquipo;
        AsignacionId = Reloj.AsignacionId;
        Activo = Reloj.Activo; DescargaDirecta = Reloj.DescargaDirecta; SoloRegistrosNuevos = Reloj.SoloRegistrosNuevos; IntervaloMinutos = Reloj.IntervaloMinutos;
        SoloEnFranja = Reloj.DescargaDesde != null;
        DescargaDesde = Reloj.DescargaDesde ?? DescargaDesde; DescargaHasta = Reloj.DescargaHasta ?? DescargaHasta;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Reloj = EsNuevo ? null : await db.Relojes.FindAsync(Id);
        if (!EsNuevo && Reloj == null) return NotFound();
        Ip = Ip.Trim();
        if (!IPAddress.TryParse(Ip, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || Ip.Count(c => c == '.') != 3)
            ModelState.AddModelError(nameof(Ip), "La dirección IP no es válida (ejemplo: 192.168.1.220).");
        if (Tipo is not (TipoReloj.Hf19n or TipoReloj.A300)) ModelState.AddModelError(nameof(Tipo), "Modelo inválido.");
        if (await db.Relojes.AnyAsync(r => r.Id != (Id ?? 0) && r.Ip == Ip && r.NumeroEquipo == NumeroEquipo))
            ModelState.AddModelError(nameof(Ip), "Ya hay otro reloj con esa IP y ese número de equipo.");
        if (SoloEnFranja && DescargaDesde == DescargaHasta) ModelState.AddModelError(nameof(DescargaDesde), "La franja de descarga tiene que tener una hora de inicio distinta de la de fin.");
        // Los HF19N numeran del 1 al 255; en los A300 de las sucursales CrossChex usa numeros mas altos (901, 962...).
        if (Tipo == TipoReloj.Hf19n && NumeroEquipo > 255) ModelState.AddModelError(nameof(NumeroEquipo), "En los HF19N el número de equipo va de 1 a 255.");
        if (AsignacionId != null && !await db.Asignaciones.AnyAsync(a => a.Id == AsignacionId)) ModelState.AddModelError(nameof(AsignacionId), "Elegí una asignación válida.");
        Asignaciones = await db.Asignaciones.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync();
        if (!ModelState.IsValid) return Page();

        if (Reloj == null)
        {
            Reloj = new Reloj { Nombre = "", Ip = Ip, CreadoEn = DateTime.UtcNow, SincronizaCronos = false };
            db.Relojes.Add(Reloj);
        }
        Reloj.Nombre = Nombre.Trim(); Reloj.Tipo = Tipo; Reloj.Ip = Ip; Reloj.Puerto = Puerto; Reloj.NumeroEquipo = NumeroEquipo;
        Reloj.AsignacionId = AsignacionId;
        Reloj.Activo = Activo; Reloj.DescargaDirecta = DescargaDirecta;
        Reloj.SoloRegistrosNuevos = Tipo == TipoReloj.A300 && SoloRegistrosNuevos; Reloj.IntervaloMinutos = IntervaloMinutos;
        Reloj.DescargaDesde = SoloEnFranja ? DescargaDesde : null;
        Reloj.DescargaHasta = SoloEnFranja ? DescargaHasta : null;
        if (QuitarClave) Reloj.ClaveCifrada = null;
        else if (!string.IsNullOrEmpty(Clave)) Reloj.ClaveCifrada = proteccion.Cifrar(Clave);
        // Al editarlo desde aca, Cronos deja de pisar sus datos.
        Reloj.SincronizaCronos = false;
        await db.SaveChangesAsync();
        var cada = Intervalos.FirstOrDefault(i => i.Minutos == IntervaloMinutos).Texto?.ToLowerInvariant() ?? $"cada {IntervaloMinutos} minutos";
        TempData["Mensaje"] = $"Listo: se guardó el reloj {Reloj.Nombre}." + (DescargaDirecta
            ? $" Descarga {cada}, {(SoloEnFranja ? $"de {DescargaDesde:HH\\:mm} a {DescargaHasta:HH\\:mm}" : "todo el día")}."
            : " Descarga automática apagada.");
        return RedirectToPage("Relojes");
    }

    public async Task<IActionResult> OnPostPonerEnHoraAsync()
    {
        var r = await db.Relojes.FindAsync(Id);
        if (r == null) return NotFound();
        r.PuestaEnHoraPedida = true; // el conector lo pone en hora en el proximo minuto
        r.PuestaEnHoraMotivo = null;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: {r.Nombre} se pone en hora en el próximo minuto, con la hora del servidor.";
        return RedirectToPage("Relojes");
    }

    public async Task<IActionResult> OnPostDescargarAhoraAsync()
    {
        var r = await db.Relojes.FindAsync(Id);
        if (r == null) return NotFound();
        if (!r.DescargaDirecta) { TempData["Error"] = "Primero activá la descarga directa de este reloj."; return RedirectToPage(new { Id }); }
        r.PedirDescarga(DateTime.Now); // el conector lo descarga en el próximo minuto (lo nuevo; sin borrar la fecha: si no, el panel avisa "nunca")
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: {r.Nombre} se descarga en el próximo minuto.";
        return RedirectToPage("Relojes");
    }
}
