using System.Globalization;
using System.Text;
using System.Text.Json;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Contratos;

/// <summary>
/// Importa la planilla de vencimientos de contratos (el Excel que exporta la herramienta que armo RRHH, o su plantilla).
/// Cruza por legajo o, si no, por el DNI del CUIT. Primero muestra que va a hacer; despues importa. Si la persona no tiene
/// CUIL en Asis, lo completa con el CUIT de la planilla. Opcionalmente da de alta a quien no esta (como "No ficha", sin legajo,
/// con el sector de la columna Sector/sucursal y la asignacion elegida: asi se cargan las sucursales).
/// </summary>
public class ImportarModel(AsistenciaContext db, Alcance alcance, Servicios.Contratos contratos, Bajas bajas) : PageModel
{
    public sealed record Fila(int Nro, string Legajo, string Nombre, string Cuit, DateOnly? Ingreso, string? Modalidad, string? Motivo, DateOnly? Fin,
        string? Decision, DateOnly? DecisionFecha, bool Consultado, bool Evaluado, bool EvaluacionPedida, string? Notas,
        int? EmpleadoId, string? EmpleadoNombre, string Resultado, bool Ok,
        bool Alta = false, string? Apellido = null, string? NombrePila = null, string? Dni = null, int? SeccionId = null, string? SectorNombre = null,
        bool RevisarNombre = false);

    /// <summary>Las altas nuevas usan numeros de reloj desde aca para abajo: no chocan con los "No ficha" de siempre (-legajo).</summary>
    public const int NumeroRelojAltasSinLegajo = -1_000_000;

    public List<Fila> Filas { get; private set; } = [];
    public string? Datos { get; private set; }
    [BindProperty] public bool DarDeAlta { get; set; }
    [BindProperty] public int? AsignacionId { get; set; }
    public List<Asignacion> Asignaciones { get; private set; } = [];

    static string Norm(string s) => new string(s.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Trim();
    static string Digitos(string s) => new(s.Where(char.IsDigit).ToArray());

    static string? Modalidad(string t)
    {
        var n = Norm(t);
        if (n.Length == 0) return null;
        if (n.Contains("indet")) return ModalidadContrato.Indeterminado;
        if (n.Contains("prueba")) return ModalidadContrato.Prueba;
        if (n.Contains("eventual")) return ModalidadContrato.Eventual;
        if (n.Contains("fijo") || n.Contains("determ")) return ModalidadContrato.PlazoFijo;
        return null;
    }

    static string? Decision(string t)
    {
        var n = Norm(t);
        if (n.Length == 0 || n.StartsWith("sin decidir")) return null;
        return DecisionContrato.Nombres.FirstOrDefault(d => Norm(d.Value) == n).Key;
    }

    public async Task OnGetAsync() => await CargarAsignacionesAsync();

    private async Task CargarAsignacionesAsync()
    {
        Asignaciones = (await alcance.AsignacionesPermitidasAsync()).OrderBy(a => a.Nombre).ToList();
        // Por defecto, la de sucursales: es para lo que se usa el alta desde la planilla.
        AsignacionId ??= Asignaciones.FirstOrDefault(a => Norm(a.Nombre).StartsWith("sucursal") || Norm(a.Nombre).StartsWith("local"))?.Id;
    }

    /// <summary>
    /// La planilla trae el apellido primero ("Cantero Gonzalez Gonzalo Ezequiel"), y puede ser doble. El apellido termina en la
    /// primera palabra que en Asis aparece mas veces como nombre de pila que como apellido; si ninguna, es solo la primera.
    /// Probado con las personas que estan en Bragatex con apellido y nombre separados: 23 de 24. Se corrige desde la ficha.
    /// </summary>
    static (string Apellido, string Nombre) Partir(string completo, Dictionary<string, int> comoNombre, Dictionary<string, int> comoApellido)
    {
        var p = completo.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length < 2) return (p.FirstOrDefault() ?? "", "");
        int corte = 1;
        for (int i = 1; i < p.Length; i++)
        {
            var w = Norm(p[i]);
            if (comoNombre.GetValueOrDefault(w) > comoApellido.GetValueOrDefault(w)) { corte = i; break; }
        }
        return (string.Join(' ', p[..corte]), string.Join(' ', p[corte..]));
    }

    /// <summary>Hay que mirar como quedo separado: alguna palabra del medio no se conoce ni como nombre ni como apellido.</summary>
    static bool NombreDudoso(string completo, Dictionary<string, int> comoNombre, Dictionary<string, int> comoApellido)
    {
        var p = completo.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Norm).ToArray();
        return p.Length > 2 && p[1..^1].Any(w => !comoNombre.ContainsKey(w) && !comoApellido.ContainsKey(w));
    }

    static Dictionary<string, int> Palabras(IEnumerable<string?> textos) =>
        textos.SelectMany(t => (t ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(Norm).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());

    public async Task<IActionResult> OnPostSimularAsync(IFormFile? archivo)
    {
        await CargarAsignacionesAsync();
        if (archivo is not { Length: > 0 }) { TempData["Error"] = "Elegí el archivo de Excel."; return RedirectToPage(); }
        if (DarDeAlta && !Asignaciones.Any(a => a.Id == AsignacionId)) { TempData["Error"] = "Elegí la asignación de las personas que se dan de alta."; return RedirectToPage(); }
        List<List<string>> hoja;
        try { using var s = archivo.OpenReadStream(); hoja = LectorXlsx.LeerTodas(s); }
        catch (Exception) { TempData["Error"] = "No se pudo leer el archivo: tiene que ser un Excel .xlsx."; return RedirectToPage(); }

        var reglas = await contratos.ReglasAsync();
        var empleados = await (await alcance.PermitidosAsync()).ToListAsync();
        var porLegajo = empleados.Where(e => int.TryParse(e.Legajo, out _)).GroupBy(e => int.Parse(e.Legajo!)).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Activo).First());
        var comoNombre = Palabras(empleados.Select(e => e.Nombre));
        var comoApellido = Palabras(empleados.Select(e => e.Apellido));
        var porDni = empleados.Where(e => !string.IsNullOrEmpty(e.Documento)).GroupBy(e => Digitos(e.Documento!).TrimStart('0')).ToDictionary(g => g.Key, g => g.First());
        // Sectores por cualquiera de sus nombres; si dos sectores comparten un nombre, ese nombre no sirve para elegir.
        // Solo los sectores de la asignacion de las altas: "Marketing" de sucursales no es el de central.
        var sectores = (await db.Secciones.AsNoTracking().Where(s => !s.EsBaja && (s.AsignacionId == AsignacionId || s.AsignacionId == null)).ToListAsync())
            .SelectMany(s => s.Claves().Select(c => (Clave: c, Sector: s))).GroupBy(x => x.Clave)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Sector).DistinctBy(s => s.Id).ToList());

        Dictionary<string, int>? col = null;
        int nro = 0;
        foreach (var fila in hoja)
        {
            nro++;
            string V(string nombre) => col != null && col.TryGetValue(nombre, out var i) && i < fila.Count ? fila[i] : "";
            // Cada hoja puede empezar con su encabezado (la planilla puede tener una hoja por mes).
            if (fila.Any(x => Norm(x) == "nombre y apellido"))
            {
                col = fila.Select((x, i) => (Norm(x), i)).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.First().i);
                continue;
            }
            if (col == null || fila.All(string.IsNullOrWhiteSpace)) continue;
            var legajo = V("legajo"); var nombre = V("nombre y apellido"); var cuit = V("cuit");
            var ingreso = LectorXlsx.Fecha(V("fecha de ingreso")); var modalidad = Modalidad(V("modalidad de contrato"));
            var fin = LectorXlsx.Fecha(V("fecha de fin"));
            if (modalidad == ModalidadContrato.Prueba && ingreso is DateOnly ing && fin == ing.AddDays(reglas.PruebaDias)) fin = null; // es el calculado
            var consulta = Norm(V("consulta de vencimiento")); var eval = Norm(V("evaluacion de desempeno"));
            Empleado? e = null;
            if (int.TryParse(Digitos(legajo), out var nleg) && nleg > 0) porLegajo.TryGetValue(nleg, out e);
            var cuitD = Digitos(cuit);
            if (e == null && cuitD.Length == 11) porDni.TryGetValue(cuitD[2..10].TrimStart('0'), out e);
            string resultado; bool ok = false;
            // Alta de quien no esta: hace falta el CUIT (de ahi sale el DNI) y que el sector se reconozca.
            bool alta = false; string? dni = null; Seccion? sector = null; var (apellido, nombrePila) = Partir(nombre, comoNombre, comoApellido);
            var sectorTexto = V("sector/sucursal").Trim();
            string? errorAlta = null;
            if (e == null && DarDeAlta)
            {
                dni = cuitD.Length == 11 ? cuitD[2..10].TrimStart('0') : null;
                if (dni == null) errorAlta = "No está en Asis y sin CUIT no se puede dar de alta";
                else if (apellido.Length == 0) errorAlta = "Falta el nombre";
                else if (sectorTexto.Length > 0 && !sectores.TryGetValue(Seccion.Clave(sectorTexto), out var candidatos))
                    errorAlta = $"No hay un sector \"{sectorTexto}\" en Asis: crealo o agregalo como otro nombre de un sector";
                else if (sectorTexto.Length > 0 && sectores[Seccion.Clave(sectorTexto)] is { Count: > 1 } varios)
                    errorAlta = $"\"{sectorTexto}\" puede ser {string.Join(" o ", varios.Select(s => s.Descripcion))}";
                else { alta = true; sector = sectorTexto.Length > 0 ? sectores[Seccion.Clave(sectorTexto)][0] : null; }
            }
            if (ingreso == null) resultado = "Falta la fecha de ingreso";
            else if (modalidad == null) resultado = "No se reconoce la modalidad";
            else if (errorAlta != null) resultado = errorAlta;
            else if (e == null && !alta) resultado = "No está en Asis (ni por legajo ni por DNI)";
            else if (Servicios.Contratos.Validar(modalidad, ingreso.Value, fin) is string err) resultado = err;
            else { ok = true; resultado = alta ? "Se da de alta (no ficha) y se importa" : "Se importa"; }
            Filas.Add(new Fila(nro, legajo, nombre, cuit, ingreso, modalidad, V("motivo").NullSiVacio(), fin, Decision(V("decision")),
                LectorXlsx.Fecha(V("fecha de la decision")), consulta.StartsWith("consultado"), eval.StartsWith("evaluada"), eval.Contains("falta evaluar"),
                V("notas").NullSiVacio(), e?.Id, e != null ? $"{e.Apellido}, {e.Nombre}" : alta ? $"{apellido}, {nombrePila}" : null, resultado, ok,
                alta, alta ? apellido : null, alta ? nombrePila : null, dni, sector?.Id, sector?.Descripcion,
                alta && NombreDudoso(nombre, comoNombre, comoApellido)));
        }
        if (col == null) { TempData["Error"] = "No encontré el encabezado: la planilla tiene que tener las columnas \"Nombre y apellido\" y \"Fecha de ingreso\"."; return RedirectToPage(); }
        Datos = JsonSerializer.Serialize(Filas.Where(f => f.Ok));
        return Page();
    }

    public async Task<IActionResult> OnPostAplicarAsync(string datos)
    {
        var filas = JsonSerializer.Deserialize<List<Fila>>(datos) ?? [];
        if (filas.Any(f => f.Alta) && (!await db.Asignaciones.AnyAsync(a => a.Id == AsignacionId && a.Activa) || !await alcance.PuedeAsignarAAsync(AsignacionId)))
        { TempData["Error"] = "La asignación elegida ya no existe: volvé a simular."; return RedirectToPage(); }

        // Altas: una por DNI (la planilla puede tener dos contratos de la misma persona). Si entre la simulacion y ahora
        // alguien la cargo, se usa esa.
        var ahora = DateTime.UtcNow;
        var altas = new Dictionary<string, Empleado>();
        int siguiente = Math.Min(NumeroRelojAltasSinLegajo, await db.Empleados.MinAsync(e => (int?)e.NumeroReloj) ?? 0) - 1;
        var existentes = (await db.Empleados.Where(e => e.Documento != null).Select(e => new { e.Id, e.Documento }).ToListAsync())
            .GroupBy(e => Digitos(e.Documento!).TrimStart('0')).ToDictionary(g => g.Key, g => g.First().Id);
        foreach (var f in filas.Where(f => f.Ok && f.Alta && f.Dni != null && !existentes.ContainsKey(f.Dni)))
        {
            if (altas.ContainsKey(f.Dni!)) continue;
            var d = Digitos(f.Cuit);
            altas[f.Dni!] = db.Empleados.Add(new Empleado
            {
                NumeroReloj = siguiente--, NoFicha = true, Apellido = f.Apellido, Nombre = f.NombrePila, Documento = f.Dni,
                Cuil = d.Length == 11 && Pages.EmpleadoModel.CuilValido(d) ? $"{d[..2]}-{d[2..10]}-{d[10]}" : null,
                FechaAlta = f.Ingreso, FechaIngreso = f.Ingreso, SeccionId = f.SeccionId, AsignacionId = AsignacionId, Activo = true,
                EstadoCambiadoPor = $"{alcance.NombreUsuario} (planilla de contratos)", EstadoCambiadoEn = ahora, CreadoEn = ahora, ActualizadoEn = ahora,
            }).Entity;
            Traslados.PeriodoInicial(db, altas[f.Dni!], f.Ingreso ?? EmpleadoAsignacion.Siempre, alcance.NombreUsuario);
        }
        await db.SaveChangesAsync();
        foreach (var (dni, emp) in altas) existentes[dni] = emp.Id;
        filas = filas.Select(f => f.Alta && f.Dni != null && existentes.TryGetValue(f.Dni, out var id) ? f with { EmpleadoId = id } : f).ToList();

        var visibles = (await (await alcance.PermitidosAsync()).Select(e => e.Id).ToListAsync()).ToHashSet();
        int nuevos = 0, actualizados = 0, cuiles = 0;
        foreach (var f in filas.Where(f => f.Ok && f.EmpleadoId is int id && visibles.Contains(id)))
        {
            var c = await db.Contratos.FirstOrDefaultAsync(x => x.EmpleadoId == f.EmpleadoId && x.Inicio == f.Ingreso && x.Modalidad == f.Modalidad);
            if (c == null) { c = db.Contratos.Add(new Contrato { EmpleadoId = f.EmpleadoId!.Value, Modalidad = f.Modalidad!, CreadoPor = $"{alcance.NombreUsuario} (planilla)", CreadoEn = DateTime.UtcNow }).Entity; nuevos++; }
            else { c.ModificadoPor = $"{alcance.NombreUsuario} (planilla)"; c.ModificadoEn = DateTime.UtcNow; actualizados++; }
            c.Inicio = f.Ingreso!.Value; c.Fin = f.Modalidad == ModalidadContrato.Indeterminado ? null : f.Fin;
            c.MotivoEventual = f.Modalidad == ModalidadContrato.Eventual ? f.Motivo : null; c.Notas = f.Notas;
            c.Decision = f.Decision; c.DecisionFecha = f.Decision == null ? null : f.DecisionFecha; c.DecisionPor = f.Decision == null ? null : "planilla";
            c.Consultado = f.Consultado; c.Evaluado = f.Evaluado; c.EvaluacionConsultada = f.EvaluacionPedida;
            // El CUIT de la planilla completa el CUIL que le falta a Asis (si es valido).
            var d = Digitos(f.Cuit);
            if (d.Length == 11 && Pages.EmpleadoModel.CuilValido(d) && await db.Empleados.FirstOrDefaultAsync(x => x.Id == f.EmpleadoId) is { Cuil: null or "" } emp)
            { emp.Cuil = $"{d[..2]}-{d[2..10]}-{d[10]}"; cuiles++; }
        }
        await db.SaveChangesAsync();

        // Las personas nuevas cuyo contrato ya termino con una decision de baja (renuncia, fin anticipado...) quedan dadas de baja.
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var idsAltas = altas.Values.Select(e => e.Id).ToHashSet();
        int bajasDadas = 0, bajasSinFecha = 0;
        foreach (var f in filas.Where(f => f.Ok && f.EmpleadoId is int id && idsAltas.Contains(id) && f.Decision != null && DecisionContrato.Bajas.ContainsKey(f.Decision)))
        {
            if (f.DecisionFecha is DateOnly fecha && fecha <= hoy) bajasDadas += await bajas.DarDeBajaAsync([f.EmpleadoId!.Value], fecha, DecisionContrato.Bajas[f.Decision!]);
            else bajasSinFecha++;
        }

        string Plural(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n} {varios}";
        TempData["Mensaje"] = $"Listo: {Plural(nuevos, "contrato nuevo", "contratos nuevos")} y {Plural(actualizados, "actualizado", "actualizados")}. CUIL completados: {cuiles}."
            + (altas.Count > 0 ? $" Personas dadas de alta: {altas.Count}, sin legajo (completalo desde su ficha)." : "")
            + (bajasDadas > 0 ? $" {Plural(bajasDadas, "quedó dada de baja", "quedaron dadas de baja")} por la decisión del contrato." : "")
            + (bajasSinFecha > 0 ? $" Hay {Plural(bajasSinFecha, "decisión de baja", "decisiones de baja")} sin fecha: cargala desde Contratos para que se dé la baja." : "");
        return RedirectToPage("Index", new { Solapa = "todos" });
    }
}

static class TextoExtension
{
    public static string? NullSiVacio(this string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
