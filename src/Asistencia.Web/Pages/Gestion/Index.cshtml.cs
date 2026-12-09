using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Gestion;

/// <summary>
/// Gestion de relojes: abrir el menu de administrador de un reloj de local para que el encargado enrole, y cerrarlo.
/// Asis le pone al 999999 un PIN para dictar y, al cerrar, otro que nadie conoce. El conector hace el cambio en el reloj
/// (ServicioFichadasSucursales); aca se pide y se sigue. Por ahora solo administradores (politica GestionarRelojes).
/// </summary>
public class IndexModel(AsistenciaContext db, Proteccion proteccion, Alcance alcance, Auditor auditor, Enrolamientos enrolamientos) : PageModel
{
    /// <summary>
    /// Altas con la orden de enrolamiento pendiente, de todas las asignaciones (Central y sucursales), agrupadas por reloj
    /// para enrolar a todos los de un local en la misma apertura.
    /// </summary>
    public List<(Reloj Reloj, List<Empleado> Empleados)> EnrolamientosPendientes { get; private set; } = [];
    public int PersonasPendientes { get; private set; }
    public sealed record Fila(Reloj Reloj, string? Asignacion, RelojAcceso? Acceso, string? Pin, RelojAcceso? Ultimo);
    public List<Fila> Relojes { get; private set; } = [];
    public List<(RelojAcceso Acceso, string Reloj)> Historial { get; private set; } = [];
    public bool HayEnCurso { get; private set; }
    /// <summary>PIN secreto que un administrador pidio ver (solo en esta respuesta, no se guarda en la pagina).</summary>
    public (string Reloj, string Pin, DateTime? Desde)? Revelado { get; private set; }
    [BindProperty(SupportsGet = true)] public string? Buscar { get; set; }

    private async Task<IQueryable<Reloj>> PermitidosAsync()
    {
        var asignaciones = (await alcance.AsignacionesPermitidasAsync()).Select(a => a.Id).ToList();
        bool todas = await alcance.PuedeAsignarAAsync(null);
        return db.Relojes.Where(r => r.Activo && r.Tipo == TipoReloj.A300
            && (todas || (r.AsignacionId != null && asignaciones.Contains(r.AsignacionId.Value))));
    }

    public async Task OnGetAsync()
    {
        await enrolamientos.ConfirmarConFichadasAsync();
        EnrolamientosPendientes = (await db.EmpleadoRelojes.AsNoTracking().Include(x => x.Empleado).Include(x => x.Reloj)
                .Where(x => x.EnroladoEn == null && x.Empleado!.Activo).ToListAsync())
            .GroupBy(x => x.RelojId)
            .Select(g => (g.First().Reloj!, g.Select(x => x.Empleado!).OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).ToList()))
            .OrderBy(x => x.Item1.Nombre).ToList();
        PersonasPendientes = EnrolamientosPendientes.SelectMany(x => x.Empleados).Select(e => e.Id).Distinct().Count();
        var relojes = await (await PermitidosAsync()).AsNoTracking().Include(r => r.Asignacion).OrderBy(r => r.Nombre).ToListAsync();
        var ids = relojes.Select(r => r.Id).ToList();
        var accesos = await db.RelojAccesos.AsNoTracking().Where(a => ids.Contains(a.RelojId)).OrderByDescending(a => a.PedidoEn).Take(500).ToListAsync();
        Relojes = relojes
            .Where(r => string.IsNullOrWhiteSpace(Buscar) || r.Nombre.Contains(Buscar.Trim(), StringComparison.OrdinalIgnoreCase) || r.Ip.Contains(Buscar.Trim()))
            .Select(r =>
            {
                var suyos = accesos.Where(a => a.RelojId == r.Id).ToList();
                var abierto = suyos.FirstOrDefault(a => EstadoAcceso.Pendiente(a.Estado));
                // El PIN del encargado se muestra mientras esta abriendo o abierto; al cerrar deja de valer.
                var pin = abierto?.Estado is EstadoAcceso.Abriendo or EstadoAcceso.Abierto ? proteccion.Descifrar(abierto.PinCifrado) : null;
                return new Fila(r, r.Asignacion?.Nombre, abierto, pin, suyos.FirstOrDefault(a => !EstadoAcceso.Pendiente(a.Estado)));
            })
            // Los que tienen algo en curso, arriba.
            .OrderBy(f => f.Acceso == null ? 1 : 0).ThenBy(f => f.Reloj.Nombre).ToList();
        HayEnCurso = accesos.Any(a => a.Estado is EstadoAcceso.Abriendo or EstadoAcceso.Cerrando);
        var nombres = relojes.ToDictionary(r => r.Id, r => r.Nombre);
        Historial = accesos.Take(40).Select(a => (a, nombres[a.RelojId])).ToList();
    }

    public async Task<IActionResult> OnPostAbrirAsync(int relojId, int minutos, string? motivo)
    {
        var reloj = await (await PermitidosAsync()).FirstOrDefaultAsync(r => r.Id == relojId);
        if (reloj == null) return NotFound();
        if (await db.RelojAccesos.AnyAsync(a => a.RelojId == relojId
                && (a.Estado == EstadoAcceso.Abriendo || a.Estado == EstadoAcceso.Abierto || a.Estado == EstadoAcceso.Cerrando)))
        {
            TempData["Error"] = $"{reloj.Nombre} ya tiene un acceso en curso.";
            return RedirectToPage(new { Buscar });
        }
        if (!AccesoAdmin.Duraciones.Contains(minutos)) minutos = AccesoAdmin.DuracionPorDefecto;
        var pin = AccesoAdmin.NuevoPin(AccesoAdmin.DigitosApertura);
        var ahora = DateTime.Now;
        var acceso = new RelojAcceso
        {
            RelojId = relojId, Estado = EstadoAcceso.Abriendo, Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim()[..Math.Min(200, motivo.Trim().Length)],
            PinCifrado = proteccion.Cifrar(pin), PedidoEn = ahora, PedidoPor = alcance.NombreUsuario, VenceEn = ahora.AddMinutes(minutos),
            Resultado = "Pedido: en unos segundos se pone el PIN en el reloj.",
        };
        db.RelojAccesos.Add(acceso);
        await db.SaveChangesAsync();
        await auditor.RegistrarAsync(AccionesAuditoria.Modificacion, $"Pidió abrir el menú de administrador de {reloj.Nombre} por {minutos} minutos." + (acceso.Motivo != null ? $" Motivo: {acceso.Motivo}" : ""),
            "reloj_accesos", acceso.Id.ToString());
        TempData["Mensaje"] = $"Listo: {reloj.Nombre} se abre en unos segundos. El PIN para el encargado aparece en la lista.";
        return RedirectToPage(new { Buscar });
    }

    public async Task<IActionResult> OnPostCerrarAsync(int accesoId)
    {
        var acceso = await db.RelojAccesos.Include(a => a.Reloj).FirstOrDefaultAsync(a => a.Id == accesoId);
        if (acceso == null || !await (await PermitidosAsync()).AnyAsync(r => r.Id == acceso.RelojId)) return NotFound();
        if (!EstadoAcceso.Pendiente(acceso.Estado) || acceso.Estado == EstadoAcceso.Cerrando)
        {
            TempData["Mensaje"] = "Ese acceso ya se está cerrando o está cerrado.";
            return RedirectToPage(new { Buscar });
        }
        // Si el conector todavia no intento abrirlo, el reloj sigue igual: alcanza con cancelar.
        if (acceso.Estado == EstadoAcceso.Abriendo && acceso.Intentos == 0)
        {
            acceso.Estado = EstadoAcceso.Cancelado;
            acceso.PinCifrado = null;
            acceso.CerradoPor = alcance.NombreUsuario;
            acceso.CerradoEn = DateTime.Now;
            acceso.Resultado = "Cancelado antes de abrir: el reloj no se tocó.";
        }
        else
        {
            acceso.Estado = EstadoAcceso.Cerrando;
            acceso.CierrePedidoEn = DateTime.Now;
            acceso.CerradoPor = alcance.NombreUsuario;
            acceso.IntentoEn = null; // el conector lo cierra en unos segundos
            acceso.Resultado = "Pedido de cierre: en unos segundos se pone un PIN nuevo.";
        }
        await db.SaveChangesAsync();
        await auditor.RegistrarAsync(AccionesAuditoria.Modificacion, $"Pidió cerrar el menú de administrador de {acceso.Reloj!.Nombre}.", "reloj_accesos", acceso.Id.ToString());
        TempData["Mensaje"] = acceso.Estado == EstadoAcceso.Cancelado
            ? $"Listo: se canceló la apertura de {acceso.Reloj.Nombre}."
            : $"Listo: {acceso.Reloj.Nombre} se cierra en unos segundos. El PIN del encargado deja de servir.";
        return RedirectToPage(new { Buscar });
    }

    /// <summary>Muestra el PIN que quedo en el reloj al cerrar (para una emergencia sin Asis). Solo administradores, auditado.</summary>
    public async Task<IActionResult> OnPostVerPinAsync(int relojId)
    {
        if (!User.IsInRole(Perfiles.Administrador)) return Forbid();
        var reloj = await (await PermitidosAsync()).FirstOrDefaultAsync(r => r.Id == relojId);
        if (reloj == null) return NotFound();
        var pin = proteccion.Descifrar(reloj.PinAdminCifrado);
        await auditor.RegistrarAsync(AccionesAuditoria.Clave, $"Vio el PIN del administrador de {reloj.Nombre}.", "relojes", reloj.Id.ToString());
        await OnGetAsync();
        if (pin == null) TempData["Error"] = $"Asis todavía no le cambió el PIN a {reloj.Nombre}.";
        else Revelado = (reloj.Nombre, pin, reloj.PinAdminEn);
        return Page();
    }
}
