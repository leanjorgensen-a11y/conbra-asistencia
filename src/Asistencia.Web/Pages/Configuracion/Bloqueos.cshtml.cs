using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>
/// Bloqueo por baja: quienes estan dados de baja en Asis y siguen enrolados en algun reloj (y podrian fichar), quienes
/// ya estan bloqueados y quienes se reactivaron y esperan que se les vuelva a habilitar. El Conector hace el trabajo;
/// aca se revisa la lista y se activa (solo administradores).
/// </summary>
public class BloqueosModel(AsistenciaContext db, ConfiguracionSistema configuracion, Alcance alcance, Auditor auditor) : PageModel
{
    public sealed record Persona(int EmpleadoId, int Numero, string Nombre, string? Legajo, DateOnly? FechaBaja, string? MotivoBaja, DateTime? UltimaFichada);
    public sealed record Credencial(string Reloj, string Respaldos, DateTime? BloqueadoEn, DateOnly? SeBorra = null);
    /// <summary>Numero enrolado en un reloj que no es de nadie en Asis (sin el 1, el 6666 ni administradores del reloj).</summary>
    public sealed record Desconocido(int Numero, string Reloj, string Respaldos, DateTime? BloqueadoEn, DateOnly? SeBorra, DateTime? UltimaFichada);
    public List<Desconocido> Desconocidos { get; private set; } = [];
    public sealed record FilaReloj(Reloj Reloj, int Enrolados, List<int> AjenosAsis);

    public bool Activado { get; private set; }
    public List<FilaReloj> Relojes { get; private set; } = [];
    public List<(Persona Persona, List<Credencial> Relojes)> Pendientes { get; private set; } = [];
    public List<(Persona Persona, List<Credencial> Relojes)> Bloqueadas { get; private set; } = [];
    public List<(Persona Persona, List<Credencial> Relojes)> AHabilitar { get; private set; } = [];
    /// <summary>Activas bloqueadas hoy por una suspension o un bloqueo de su ficha (numero -> motivo).</summary>
    public List<(Persona Persona, List<Credencial> Relojes)> Sancionadas { get; private set; } = [];
    public Dictionary<int, string> Motivos { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Activado = (await configuracion.ObtenerAsync()).BloqueoPorBaja;
        var relojes = await db.Relojes.AsNoTracking().Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n).OrderBy(r => r.Nombre).ToListAsync();
        var enrolados = await db.RelojEnrolados.AsNoTracking().ToListAsync();
        var bloqueos = await db.RelojBloqueos.AsNoTracking().ToListAsync();
        var empleados = await db.Empleados.AsNoTracking()
            .Select(e => new { e.Id, e.NumeroReloj, e.Activo, e.Apellido, e.Nombre, e.Legajo, e.FechaBaja, e.MotivoBaja }).ToListAsync();
        var porNumero = empleados.ToDictionary(e => e.NumeroReloj);
        var nombreReloj = relojes.ToDictionary(r => r.Id, r => r.Nombre);

        Relojes = relojes.Select(r =>
        {
            var suyos = enrolados.Where(x => x.RelojId == r.Id).Select(x => x.NumeroReloj).ToList();
            return new FilaReloj(r, suyos.Count, enrolados.Where(x => x.RelojId == r.Id && !x.Administrador && !porNumero.ContainsKey(x.NumeroReloj)
                && !PlanBloqueos.Protegidos.Contains(x.NumeroReloj)).Select(x => x.NumeroReloj).Order().ToList());
        }).ToList();

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var motivos = await db.EmpleadoBloqueos.AsNoTracking().Where(b => b.LevantadoEn == null && b.Desde <= hoy && (b.Hasta == null || b.Hasta >= hoy))
            .Select(b => new { b.Empleado!.NumeroReloj, Texto = b.Motivo + (b.Hasta == null ? " (sin fecha de fin)" : " (hasta el " + b.Hasta.Value.ToString("dd/MM") + ")") }).ToListAsync();
        motivos.AddRange(await db.Sanciones.AsNoTracking().Where(x => x.AnuladaEn == null && x.Dias > 0 && x.Desde <= hoy && x.Hasta >= hoy)
            .Select(x => new { x.Empleado!.NumeroReloj, Texto = "Suspensión hasta el " + x.Hasta!.Value.ToString("dd/MM") }).ToListAsync());
        Motivos = motivos.GroupBy(m => m.NumeroReloj).ToDictionary(g => g.Key, g => g.First().Texto);

        // Pendiente: de baja y enrolado en un reloj donde todavia no se bloqueo. A habilitar: bloqueado, activo y sin motivo.
        var bloqueado = bloqueos.Select(b => (b.RelojId, b.NumeroReloj)).ToHashSet();
        var pendientes = enrolados.Where(x => nombreReloj.ContainsKey(x.RelojId) && porNumero.TryGetValue(x.NumeroReloj, out var e) && !e.Activo
            && !bloqueado.Contains((x.RelojId, x.NumeroReloj)))
            .Select(x => (x.NumeroReloj, new Credencial(nombreReloj[x.RelojId], RespaldosTexto(x.Respaldos), null))).ToList();
        var yaBloqueadas = bloqueos.Where(b => nombreReloj.ContainsKey(b.RelojId) && porNumero.TryGetValue(b.NumeroReloj, out var e) && !e.Activo)
            .Select(b => (b.NumeroReloj, new Credencial(nombreReloj[b.RelojId], "todas", b.BloqueadoEn,
                PlanBloqueos.SeBorraEl(new(b.NumeroReloj, b.BloqueadoEn), esBaja: true, porNumero[b.NumeroReloj].FechaBaja, esDesconocido: false, Activado)))).ToList();
        var desconocidos = enrolados.Where(x => nombreReloj.ContainsKey(x.RelojId) && !x.Administrador && !porNumero.ContainsKey(x.NumeroReloj)
            && !PlanBloqueos.Protegidos.Contains(x.NumeroReloj)).ToList();
        var aHabilitar = bloqueos.Where(b => nombreReloj.ContainsKey(b.RelojId) && porNumero.TryGetValue(b.NumeroReloj, out var e) && e.Activo && !Motivos.ContainsKey(b.NumeroReloj))
            .Select(b => (b.NumeroReloj, new Credencial(nombreReloj[b.RelojId], "todas", b.BloqueadoEn))).ToList();
        // Activas con motivo: en cada reloj donde estan enroladas, bloqueadas o por bloquear.
        var sancionadas = enrolados.Where(x => nombreReloj.ContainsKey(x.RelojId) && Motivos.ContainsKey(x.NumeroReloj) && porNumero.TryGetValue(x.NumeroReloj, out var e) && e.Activo)
            .Select(x => (x.NumeroReloj, new Credencial(nombreReloj[x.RelojId], RespaldosTexto(x.Respaldos),
                bloqueos.FirstOrDefault(b => b.RelojId == x.RelojId && b.NumeroReloj == x.NumeroReloj)?.BloqueadoEn))).ToList();

        var numeros = pendientes.Concat(yaBloqueadas).Concat(aHabilitar).Concat(sancionadas).Select(x => x.NumeroReloj)
            .Concat(desconocidos.Select(x => x.NumeroReloj)).Distinct().ToList();
        var ultimas = await db.FichadasOriginales.AsNoTracking().Where(f => numeros.Contains(f.UsuarioIdRaw))
            .GroupBy(f => f.UsuarioIdRaw).Select(g => new { g.Key, Ultima = g.Max(f => f.FechaHora) }).ToDictionaryAsync(x => x.Key, x => (DateTime?)x.Ultima);
        // Tambien el historial que vino de Cronos (hasta que Asis empezo a descargar los relojes).
        var deCronos = await db.FichadasCronos.AsNoTracking().Where(f => numeros.Contains(f.NumeroReloj) && !f.BorradaEnCronos)
            .GroupBy(f => f.NumeroReloj).Select(g => new { g.Key, Ultima = g.Max(f => f.FechaHora) }).ToListAsync();
        foreach (var c in deCronos)
            if (!ultimas.TryGetValue(c.Key, out var u) || u < c.Ultima) ultimas[c.Key] = c.Ultima;

        List<(Persona, List<Credencial>)> Agrupar(IEnumerable<(int Numero, Credencial C)> filas) => filas
            .GroupBy(x => x.Numero)
            .Select(g =>
            {
                var e = porNumero[g.Key];
                return (new Persona(e.Id, e.NumeroReloj, $"{e.Apellido}, {e.Nombre}", e.Legajo, e.FechaBaja, e.MotivoBaja, ultimas.GetValueOrDefault(g.Key)),
                    g.Select(x => x.C).OrderBy(c => c.Reloj).ToList());
            })
            .OrderBy(x => x.Item1.Nombre).ToList();
        // Primero las que ficharon mas recientemente: son las que conviene revisar (baja mal cargada o que siguen viniendo).
        Pendientes = Agrupar(pendientes).OrderByDescending(x => x.Item1.UltimaFichada ?? DateTime.MinValue).ThenBy(x => x.Item1.Nombre).ToList();
        Bloqueadas = Agrupar(yaBloqueadas);
        AHabilitar = Agrupar(aHabilitar);
        Sancionadas = Agrupar(sancionadas);
        Desconocidos = desconocidos.Select(x =>
        {
            var b = bloqueos.FirstOrDefault(b => b.RelojId == x.RelojId && b.NumeroReloj == x.NumeroReloj);
            return new Desconocido(x.NumeroReloj, nombreReloj[x.RelojId], RespaldosTexto(x.Respaldos), b?.BloqueadoEn,
                b == null ? null : PlanBloqueos.SeBorraEl(new(b.NumeroReloj, b.BloqueadoEn), false, null, esDesconocido: true, Activado),
                ultimas.GetValueOrDefault(x.NumeroReloj));
        }).OrderByDescending(d => d.UltimaFichada ?? DateTime.MinValue).ThenBy(d => d.Numero).ThenBy(d => d.Reloj).ToList();
    }

    /// <summary>Respaldos del HF19N en palabras (probado en Administracion el 19/10/2026: 11 tarjeta, 17 cara; 0-9 huellas).</summary>
    public static string RespaldosTexto(string respaldos)
    {
        var r = respaldos.Split(',').Select(int.Parse).ToList();
        var partes = new List<string>();
        if (r.Contains(17)) partes.Add("cara");
        if (r.Any(b => b is >= 0 and <= 9)) partes.Add("huella");
        if (r.Contains(11)) partes.Add("tarjeta");
        if (r.Contains(10) || r.Contains(15)) partes.Add("clave");
        return partes.Count > 0 ? string.Join(", ", partes) : "otras";
    }

    public async Task<IActionResult> OnPostActivarAsync(bool activar)
    {
        if (!User.IsInRole(Perfiles.Administrador)) return Forbid();
        await configuracion.GuardarAsync(new Dictionary<string, string?> { [nameof(ValoresConfiguracion.BloqueoPorBaja)] = activar ? "S" : "N" }, alcance.NombreUsuario);
        await auditor.RegistrarAsync(AccionesAuditoria.Modificacion, activar ? "Activó el bloqueo por baja en los relojes." : "Desactivó el bloqueo por baja en los relojes.", "parametros");
        TempData["Mensaje"] = activar
            ? "Listo: el bloqueo quedó activado. En los próximos minutos se bloquea a las personas de la lista."
            : "Listo: el bloqueo quedó desactivado. Las personas que ya se bloquearon siguen bloqueadas.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostLeerAsync()
    {
        if (!User.IsInRole(Perfiles.Administrador)) return Forbid();
        await db.Relojes.Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n).ExecuteUpdateAsync(s => s.SetProperty(r => r.UsuariosLeidosEn, (DateTime?)null));
        TempData["Mensaje"] = "Listo: en el próximo minuto se vuelve a leer quién está enrolado en cada reloj.";
        return RedirectToPage();
    }
}
