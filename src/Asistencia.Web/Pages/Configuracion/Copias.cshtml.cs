using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>
/// Copia de seguridad de los relojes: cuanto de lo que tiene cada reloj (cara, huellas, tarjeta, clave de las personas
/// activas) ya esta guardado en Asis, quien no tiene copia, y la restauracion de un reloj borrado o reemplazado. El Conector
/// hace el trabajo (ver PlanCopias); restaurar y aceptar una lista nueva es solo para administradores.
/// </summary>
public class CopiasModel(AsistenciaContext db, Auditor auditor, Alcance alcance) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Reloj { get; set; }

    public sealed record Persona(int EmpleadoId, int Numero, string Nombre, string Falta);
    public sealed record FilaReloj(Reloj Reloj, int Activos, int Completos, Dictionary<string, int> Faltan, int Pendientes, int ConError,
        int ARestaurar, int PersonasARestaurar, List<Persona> SinCopia);
    public sealed record FilaCopia(DateTime PedidoEn, int EmpleadoId, string Persona, string Credencial, string Motivo, string? PedidoPor,
        DateTime? HechaEn, bool Cancelado, int Intentos, string? Resultado);

    public List<FilaReloj> Relojes { get; private set; } = [];
    public FilaReloj? Elegido { get; private set; }
    public List<FilaCopia> Ultimas { get; private set; } = [];
    /// <summary>Tipo de plantilla -> personas con copia en Asis.</summary>
    public Dictionary<string, int> EnAsis { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var relojes = await db.Relojes.AsNoTracking().Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n).OrderBy(r => r.Nombre).ToListAsync();
        var empleados = await db.Empleados.AsNoTracking().Where(e => e.Activo)
            .Select(e => new { e.Id, e.NumeroReloj, e.Apellido, e.Nombre }).ToListAsync();
        var activos = empleados.ToDictionary(e => e.NumeroReloj, e => e.Id);
        var nombres = empleados.ToDictionary(e => e.Id, e => $"{e.Apellido}, {e.Nombre}");
        var plantillas = await db.PlantillasBiometricas.AsNoTracking()
            .Select(p => new { p.EmpleadoId, p.Tipo, p.Indice, ConDatos = p.Datos.Length > 0 }).ToListAsync();
        EnAsis = plantillas.Where(p => p.ConDatos).GroupBy(p => p.Tipo).ToDictionary(g => g.Key, g => g.Select(p => p.EmpleadoId).Distinct().Count());
        Dictionary<int, IReadOnlySet<int>> Mapa(bool conDatos) => plantillas.Where(p => !conDatos || p.ConDatos)
            .Select(p => (p.EmpleadoId, R: PlanCopias.Respaldo(p.Tipo, p.Indice))).Where(p => p.R != null)
            .GroupBy(p => p.EmpleadoId).ToDictionary(g => g.Key, g => (IReadOnlySet<int>)g.Select(p => p.R!.Value).ToHashSet());
        var guardado = Mapa(conDatos: false);
        var escribible = Mapa(conDatos: true);
        var enrolados = (await db.RelojEnrolados.AsNoTracking().ToListAsync()).ToLookup(x => x.RelojId,
            x => new PlanCopias.Enrolado(x.NumeroReloj, PlanCopias.Respaldos(x.Respaldos), x.Administrador));
        var copias = await db.RelojCopias.AsNoTracking().Where(c => c.HechaEn == null)
            .GroupBy(c => c.RelojId).Select(g => new { g.Key, Pendientes = g.Count(c => !c.Cancelado), ConError = g.Count(c => !c.Cancelado && c.Intentos > 0) })
            .ToDictionaryAsync(x => x.Key);

        foreach (var r in relojes)
        {
            var lista = enrolados[r.Id].ToList();
            var suyos = lista.Where(e => !e.Administrador && activos.ContainsKey(e.NumeroReloj)).ToList();
            var faltantes = PlanCopias.Faltantes(lista, activos, guardado);
            var faltan = faltantes.GroupBy(f => PlanCopias.Plantilla(f.Respaldo)!.Value.Tipo).ToDictionary(g => g.Key, g => g.Select(f => f.EmpleadoId).Distinct().Count());
            var sinCopia = faltantes.GroupBy(f => (f.EmpleadoId, f.NumeroReloj))
                .Select(g => new Persona(g.Key.EmpleadoId, g.Key.NumeroReloj, nombres[g.Key.EmpleadoId], string.Join(", ", g.Select(f => PlanCopias.Nombre(f.Respaldo)))))
                .OrderBy(p => p.Nombre).ToList();
            var (aRestaurar, _) = PlanCopias.Restaurar(lista, activos, escribible);
            var c = copias.GetValueOrDefault(r.Id);
            Relojes.Add(new FilaReloj(r, suyos.Count, suyos.Count - sinCopia.Count, faltan, c?.Pendientes ?? 0, c?.ConError ?? 0,
                aRestaurar.Count, aRestaurar.Select(p => p.EmpleadoId).Distinct().Count(), sinCopia));
        }

        Elegido = Relojes.FirstOrDefault(f => f.Reloj.Id == Reloj);
        if (Elegido != null)
            Ultimas = (await db.RelojCopias.AsNoTracking().Where(c => c.RelojId == Elegido.Reloj.Id)
                    .OrderByDescending(c => c.HechaEn == null && !c.Cancelado).ThenByDescending(c => c.Id).Take(100)
                    .Select(c => new { c, c.Empleado!.Apellido, c.Empleado.Nombre }).ToListAsync())
                .Select(x => new FilaCopia(x.c.PedidoEn, x.c.EmpleadoId, $"{x.Apellido}, {x.Nombre} ({x.c.NumeroReloj})", PlanCopias.Nombre(x.c.Respaldo),
                    x.c.Motivo, x.c.PedidoPor, x.c.HechaEn, x.c.Cancelado, x.c.Intentos, x.c.Resultado))
                .ToList();
    }

    /// <summary>Escribe en el reloj lo que tenia cada persona activa segun su ultima lista buena (sin pisar lo que ya tiene).</summary>
    public async Task<IActionResult> OnPostRestaurarAsync(int reloj)
    {
        if (!User.IsInRole(Perfiles.Administrador)) return Forbid();
        var r = await db.Relojes.FirstOrDefaultAsync(x => x.Id == reloj && x.Activo && x.Tipo == TipoReloj.Hf19n);
        if (r == null) return NotFound();
        var lista = (await db.RelojEnrolados.Where(x => x.RelojId == reloj).ToListAsync())
            .Select(x => new PlanCopias.Enrolado(x.NumeroReloj, PlanCopias.Respaldos(x.Respaldos), x.Administrador)).ToList();
        var activos = await db.Empleados.Where(e => e.Activo).ToDictionaryAsync(e => e.NumeroReloj, e => e.Id);
        var enAsis = (await db.PlantillasBiometricas.Where(p => p.Datos.Length > 0).Select(p => new { p.EmpleadoId, p.Tipo, p.Indice }).ToListAsync())
            .Select(p => (p.EmpleadoId, R: PlanCopias.Respaldo(p.Tipo, p.Indice))).Where(p => p.R != null)
            .GroupBy(p => p.EmpleadoId).ToDictionary(g => g.Key, g => (IReadOnlySet<int>)g.Select(p => p.R!.Value).ToHashSet());
        var (pedidos, faltan) = PlanCopias.Restaurar(lista, activos, enAsis);
        var yaPedidas = (await db.RelojCopias.Where(c => c.RelojId == reloj && c.HechaEn == null && !c.Cancelado)
            .Select(c => new { c.NumeroReloj, c.Respaldo }).ToListAsync()).Select(c => (c.NumeroReloj, c.Respaldo)).ToHashSet();
        var nuevos = pedidos.Where(p => !yaPedidas.Contains((p.NumeroReloj, p.Respaldo))).ToList();
        foreach (var p in nuevos)
            db.RelojCopias.Add(new RelojCopia
            {
                RelojId = reloj, EmpleadoId = p.EmpleadoId, NumeroReloj = p.NumeroReloj, Respaldo = p.Respaldo, Motivo = MotivoCopia.Restauracion,
                PedidoEn = DateTime.Now, PedidoPor = alcance.NombreUsuario,
            });
        await db.SaveChangesAsync();
        int personas = nuevos.Select(p => p.EmpleadoId).Distinct().Count();
        await auditor.RegistrarAsync(AccionesAuditoria.Modificacion,
            $"Pidió restaurar el reloj {r.Nombre} desde Asis: {nuevos.Count} credenciales de {personas} personas ({faltan.Count} personas sin copia completa en Asis).", "relojes", r.Id.ToString());
        TempData["Mensaje"] = $"Listo: el Conector empieza a escribir en {r.Nombre} {nuevos.Count} credenciales de {personas} personas (de a 60 por minuto, sin pisar lo que el reloj ya tiene)."
            + (faltan.Count > 0 ? $" {faltan.Count} personas no tienen copia completa en Asis: lo que les falta hay que enrolarlo en el reloj (ver la lista)." : "");
        return RedirectToPage(new { Reloj = reloj });
    }

    /// <summary>La lista que vino casi vacia es la correcta (por ejemplo, se vacio el reloj a proposito): se guarda en la proxima lectura.</summary>
    public async Task<IActionResult> OnPostAceptarListaAsync(int reloj)
    {
        if (!User.IsInRole(Perfiles.Administrador)) return Forbid();
        var r = await db.Relojes.FindAsync(reloj);
        if (r == null) return NotFound();
        r.ListaNuevaAceptada = true;
        r.UsuariosLeidosEn = null; // el Conector la lee en el proximo minuto
        await db.SaveChangesAsync();
        await auditor.RegistrarAsync(AccionesAuditoria.Modificacion, $"Aceptó la lista nueva del reloj {r.Nombre} (reemplaza a la anterior).", "relojes", r.Id.ToString());
        TempData["Mensaje"] = $"Listo: en el próximo minuto se lee la lista de {r.Nombre} y reemplaza a la anterior.";
        return RedirectToPage(new { Reloj = reloj });
    }

    public async Task<IActionResult> OnPostLeerAsync(int reloj)
    {
        if (!User.IsInRole(Perfiles.Administrador)) return Forbid();
        await db.Relojes.Where(r => r.Id == reloj).ExecuteUpdateAsync(s => s.SetProperty(r => r.UsuariosLeidosEn, (DateTime?)null));
        TempData["Mensaje"] = "Listo: en el próximo minuto se vuelve a leer quién está enrolado en ese reloj, y después se copia a Asis lo que falte.";
        return RedirectToPage(new { Reloj = reloj });
    }
}
