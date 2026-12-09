using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

/// <summary>
/// Alta y edicion de horarios, con los mismos conceptos que Cronos (manual de Asis XXI):
/// jornadas corridas, partidas o flexibles, que se repiten por dia de la semana o en ciclo (rotativos).
/// Las horas se escriben como en un reloj; la salida mas temprano que la entrada es del dia siguiente.
/// </summary>
public class HorarioEditarModel(AsistenciaContext db, ConfiguracionSistema configuracion, Asistencia.Web.Servicios.Alcance alcance) : PageModel
{
    public sealed class JornadaForm
    {
        public List<int> Dias { get; set; } = [];
        public int? DiasCiclo { get; set; }
        public bool Optativa { get; set; }
        public bool Compensable { get; set; }
        public string? Entra1 { get; set; }
        public string? Sale1 { get; set; }
        public string? Entra2 { get; set; }
        public string? Sale2 { get; set; }
        public string? PausaDesde { get; set; }
        public string? PausaHasta { get; set; }
        public string? PausaTiempo { get; set; }
        public string? ExtrasDesde { get; set; }
        public string? ExtrasHasta { get; set; }
        public int? ConceptoAntes { get; set; }
        public int? ConceptoIntermedias { get; set; }
        public int? ConceptoDespues { get; set; }
        public int? Concepto1 { get; set; }
        public string? Cantidad1 { get; set; }
        public int? Concepto2 { get; set; }
        public string? Cantidad2 { get; set; }
        public int? Concepto3 { get; set; }
        public string? Cantidad3 { get; set; }
        public string? EntradaTope { get; set; }
        public bool EntradaTopeSiguiente { get; set; }
        public string? CambioDia { get; set; }
        public bool CambioDiaSiguiente { get; set; }
        /// <summary>Dato de Cronos sin pantalla todavia: se conserva tal cual.</summary>
        public int? EntradaMinima { get; set; }
    }

    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    /// <summary>Al crear: horario del que se copian los datos.</summary>
    [BindProperty(SupportsGet = true)] public int? Copiar { get; set; }

    [BindProperty] public string Codigo { get; set; } = "";
    [BindProperty] public string Descripcion { get; set; } = "";
    [BindProperty] public string Tipo { get; set; } = TipoHorario.Corrido;
    [BindProperty] public bool Rotativo { get; set; }
    [BindProperty] public string Calculo { get; set; } = "P";
    [BindProperty] public int ToleranciaEntrada1 { get; set; }
    [BindProperty] public int ToleranciaSalida1 { get; set; }
    [BindProperty] public int ToleranciaEntrada2 { get; set; }
    [BindProperty] public int ToleranciaSalida2 { get; set; }
    [BindProperty] public string PausaDescuento { get; set; } = DescuentoPausa.No;
    /// <summary>Flexible: cuenta de la primera a la ultima fichada (<see cref="DescuentoPausa.SinControl"/>).</summary>
    [BindProperty] public bool SalidasSinDescontar { get; set; }
    [BindProperty] public bool SalidasLibres { get; set; }
    [BindProperty] public bool PausaPagaExtra { get; set; }
    [BindProperty] public string Nocturnas { get; set; } = ModoNocturnas.General;
    [BindProperty] public TimeOnly? NocturnasDesde { get; set; }
    [BindProperty] public TimeOnly? NocturnasHasta { get; set; }
    [BindProperty] public string? ModoSabado { get; set; }
    [BindProperty] public int? AsignacionId { get; set; }
    public List<Asignacion> Asignaciones { get; private set; } = [];
    [BindProperty, System.ComponentModel.DataAnnotations.StringLength(500)] public string? Observaciones { get; set; }
    /// <summary>Franja nocturna general de Configuracion, para mostrarla ("21:00 a 06:00").</summary>
    public string NocturnasGeneral { get; private set; } = "";
    [BindProperty] public List<JornadaForm> Jornadas { get; set; } = [];

    public Horario? Horario { get; private set; }
    public List<Concepto> Conceptos { get; private set; } = [];
    public int Personas { get; private set; }

    public static readonly string[] NombresDias = ["Lun", "Mar", "Mié", "Jue", "Vie", "Sáb", "Dom"];

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await CargarAsync()) return NotFound();
        var origen = Horario ?? (Copiar is int c ? await db.Horarios.AsNoTracking().Include(h => h.Jornadas).FirstOrDefaultAsync(h => h.Id == c) : null);
        if (origen == null)
        {
            Jornadas = [new JornadaForm { Dias = [0, 1, 2, 3, 4] }];
            AsignacionId = (await alcance.FiltroAsync()).Id; // uno nuevo, de lo que se esta viendo arriba
            return Page();
        }
        AsignacionId = origen.AsignacionId;
        Codigo = Horario == null ? "" : origen.Codigo;
        Descripcion = Horario == null ? $"Copia de {origen.Descripcion}" : origen.Descripcion;
        Tipo = origen.Tipo;
        Rotativo = origen.Rotativo;
        Calculo = origen.Calculo ?? "P";
        ToleranciaEntrada1 = origen.ToleranciaEntrada1; ToleranciaSalida1 = origen.ToleranciaSalida1;
        ToleranciaEntrada2 = origen.ToleranciaEntrada2; ToleranciaSalida2 = origen.ToleranciaSalida2;
        PausaDescuento = origen.PausaDescuento;
        SalidasSinDescontar = origen.PausaDescuento == DescuentoPausa.SinControl;
        SalidasLibres = origen.SalidasLibres;
        PausaPagaExtra = origen.PausaPagaExtra;
        Nocturnas = origen.Nocturnas;
        NocturnasDesde = origen.NocturnasDesde is int nd ? TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(nd)) : null;
        NocturnasHasta = origen.NocturnasHasta is int nh ? TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(nh)) : null;
        ModoSabado = origen.ModoSabado;
        Observaciones = origen.Observaciones;
        Jornadas = origen.Jornadas.OrderBy(j => j.Orden).Select(AFormulario).ToList();
        if (Jornadas.Count == 0) Jornadas.Add(new JornadaForm());
        return Page();
    }

    /// <summary>Guardar, o agregar / quitar una jornada sin guardar (el formulario se vuelve a mostrar).</summary>
    public async Task<IActionResult> OnPostAsync(string? accion)
    {
        if (!await CargarAsync()) return NotFound();
        ModelState.Clear();
        if (accion == "agregar")
        {
            Jornadas.Add(new JornadaForm());
            return Page();
        }
        if (accion?.StartsWith("quitar-") == true && int.TryParse(accion[7..], out int quitar) && quitar < Jornadas.Count)
        {
            Jornadas.RemoveAt(quitar);
            if (Jornadas.Count == 0) Jornadas.Add(new JornadaForm());
            return Page();
        }

        var jornadas = Validar();
        if (!ModelState.IsValid) return Page();

        var h = Horario != null ? await db.Horarios.Include(x => x.Jornadas).FirstAsync(x => x.Id == Id) : null;
        if (h == null)
        {
            h = new Horario { Codigo = "", Descripcion = "", Tipo = "", SincronizaCronos = false };
            db.Horarios.Add(h);
        }
        h.Codigo = Codigo.Trim();
        h.Descripcion = Descripcion.Trim();
        h.Tipo = Tipo;
        h.Rotativo = Rotativo;
        h.Calculo = Calculo;
        h.ToleranciaEntrada1 = ToleranciaEntrada1; h.ToleranciaSalida1 = ToleranciaSalida1;
        h.ToleranciaEntrada2 = Tipo == TipoHorario.Partido ? ToleranciaEntrada2 : 0;
        h.ToleranciaSalida2 = Tipo == TipoHorario.Partido ? ToleranciaSalida2 : 0;
        h.PausaDescuento = Tipo == TipoHorario.Corrido ? PausaDescuento
            : Tipo == TipoHorario.Flexible && SalidasSinDescontar ? DescuentoPausa.SinControl : DescuentoPausa.No;
        h.PausaPagaExtra = Tipo == TipoHorario.Corrido && PausaPagaExtra;
        h.SalidasLibres = SalidasLibres;
        h.Nocturnas = Nocturnas;
        h.NocturnasDesde = Nocturnas == ModoNocturnas.Propias ? NocturnasDesde!.Value.Hour * 60 + NocturnasDesde.Value.Minute : null;
        h.NocturnasHasta = Nocturnas == ModoNocturnas.Propias ? NocturnasHasta!.Value.Hour * 60 + NocturnasHasta.Value.Minute : null;
        h.AsignacionId = AsignacionId != null && Asignaciones.Any(a => a.Id == AsignacionId) ? AsignacionId : null;
        h.ModoSabado = ModoSabado != null && Asistencia.Datos.Entidades.ModoSabado.Nombres.ContainsKey(ModoSabado) ? ModoSabado : null;
        h.Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim();
        h.Activo = true;
        h.SincronizaCronos = false; // desde ahora se maneja aca: Cronos ya no lo pisa
        h.Jornadas.Clear();
        h.Jornadas.AddRange(jornadas);
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: se guardó el horario {h.Descripcion}.";
        return RedirectToPage("Horarios");
    }

    public async Task<IActionResult> OnPostBajaAsync()
    {
        if (!await CargarAsync() || Horario == null) return NotFound();
        if (Personas > 0)
        {
            TempData["Error"] = $"No se puede dar de baja: lo tienen {Personas} personas. Primero hay que cambiarles el horario.";
            return RedirectToPage(new { Id });
        }
        var h = await db.Horarios.FirstAsync(x => x.Id == Id);
        h.Activo = false;
        h.SincronizaCronos = false;
        await db.SaveChangesAsync();
        TempData["Mensaje"] = $"Listo: se dio de baja el horario {h.Descripcion}.";
        return RedirectToPage("Horarios");
    }

    private async Task<bool> CargarAsync()
    {
        Conceptos = await db.Conceptos.AsNoTracking().Where(c => c.Tipo == "H").OrderBy(c => c.Id).ToListAsync();
        var cfg = await configuracion.ObtenerAsync();
        NocturnasGeneral = $"{ConfiguracionSistema.Hora(cfg.NocturnasDesde)} a {ConfiguracionSistema.Hora(cfg.NocturnasHasta)}";
        Asignaciones = await db.Asignaciones.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync();
        if (Id == 0) return true;
        Horario = await db.Horarios.AsNoTracking().Include(h => h.Jornadas).FirstOrDefaultAsync(h => h.Id == Id);
        if (Horario == null) return false;
        Personas = await db.EmpleadoHorarios.CountAsync(x => x.HorarioId == Id && x.VigenteHasta == null && x.Empleado!.Activo);
        return true;
    }

    private static JornadaForm AFormulario(Jornada j) => new()
    {
        Dias = Enumerable.Range(0, 7).Where(i => j.DiasSemana.Length == 7 && j.DiasSemana[i] == '1').ToList(),
        DiasCiclo = j.DiasCiclo,
        Optativa = j.Optativa, Compensable = j.Compensable,
        Entra1 = HorasTexto.Mostrar(j.Entrada1), Sale1 = HorasTexto.Mostrar(j.Salida1),
        Entra2 = HorasTexto.Mostrar(j.Entrada2), Sale2 = HorasTexto.Mostrar(j.Salida2),
        PausaDesde = HorasTexto.Mostrar(j.PausaDesde), PausaHasta = HorasTexto.Mostrar(j.PausaHasta),
        PausaTiempo = HorasTexto.MostrarDuracion(j.PausaMinutos),
        ExtrasDesde = HorasTexto.Mostrar(j.VentanaDesde), ExtrasHasta = HorasTexto.Mostrar(j.VentanaHasta),
        ConceptoAntes = j.ConceptoAntesId, ConceptoIntermedias = j.ConceptoDentroId, ConceptoDespues = j.ConceptoDespuesId,
        Concepto1 = j.Concepto1Id, Cantidad1 = HorasTexto.MostrarDuracion(j.Cantidad1),
        Concepto2 = j.Concepto2Id, Cantidad2 = HorasTexto.MostrarDuracion(j.Cantidad2),
        Concepto3 = j.Concepto3Id, Cantidad3 = HorasTexto.MostrarDuracion(j.Cantidad3),
        EntradaTope = HorasTexto.Mostrar(j.EntradaTope), EntradaTopeSiguiente = j.EntradaTope >= 1440,
        CambioDia = HorasTexto.Mostrar(j.CambioDia), CambioDiaSiguiente = j.CambioDia >= 1440,
        EntradaMinima = j.EntradaMinima,
    };

    /// <summary>Revisa el formulario y arma las jornadas. Los errores quedan en ModelState.</summary>
    private List<Jornada> Validar()
    {
        Codigo = Codigo?.Trim() ?? ""; Descripcion = Descripcion?.Trim() ?? "";
        if (Codigo.Length == 0) ModelState.AddModelError(nameof(Codigo), "Falta el código del horario.");
        if (Codigo.Length > 20) ModelState.AddModelError(nameof(Codigo), "El código puede tener hasta 20 letras.");
        if (Descripcion.Length == 0) ModelState.AddModelError(nameof(Descripcion), "Falta el nombre del horario.");
        if (Descripcion.Length > 60) ModelState.AddModelError(nameof(Descripcion), "El nombre puede tener hasta 60 letras.");
        if (Codigo.Length > 0 && db.Horarios.Any(h => h.Id != Id && h.Activo && h.Codigo.ToLower() == Codigo.ToLower()))
            ModelState.AddModelError(nameof(Codigo), $"Ya hay otro horario con el código {Codigo}.");
        if (Tipo is not (TipoHorario.Corrido or TipoHorario.Partido or TipoHorario.Flexible)) Tipo = TipoHorario.Corrido;
        if (Calculo is not ("P" or "T")) Calculo = "P";
        if (PausaDescuento is not (DescuentoPausa.No or DescuentoPausa.Teorica or DescuentoPausa.Real)) PausaDescuento = DescuentoPausa.No;
        if (Nocturnas is not (ModoNocturnas.General or ModoNocturnas.Propias or ModoNocturnas.No)) Nocturnas = ModoNocturnas.General;
        if (Nocturnas == ModoNocturnas.Propias && (NocturnasDesde == null || NocturnasHasta == null))
            ModelState.AddModelError(nameof(NocturnasDesde), "Indicá desde y hasta qué hora se cuentan las horas nocturnas.");
        else if (Nocturnas == ModoNocturnas.Propias && NocturnasDesde == NocturnasHasta)
            ModelState.AddModelError(nameof(NocturnasDesde), "La franja nocturna tiene que empezar y terminar a distinta hora.");
        foreach (var (nombre, valor) in new[] { ("de llegada", ToleranciaEntrada1), ("de salida", ToleranciaSalida1), ("de llegada a la vuelta", ToleranciaEntrada2), ("de salida a la vuelta", ToleranciaSalida2) })
            if (valor is < 0 or > 240) ModelState.AddModelError("", $"La tolerancia {nombre} tiene que estar entre 0 y 240 minutos.");

        var conceptos = Conceptos.Select(c => c.Id).ToHashSet();
        var resultado = new List<Jornada>();
        var diasUsados = new Dictionary<int, int>();
        for (int i = 0; i < Jornadas.Count; i++)
        {
            var f = Jornadas[i];
            string n = Jornadas.Count == 1 ? "" : $"Jornada {i + 1}: ";
            void Error(string texto) => ModelState.AddModelError("", n.Length > 0 ? n + texto : char.ToUpper(texto[0]) + texto[1..]);
            int? Hora(string? texto, string campo)
            {
                if (HorasTexto.TryHora(texto, out var m)) return m;
                Error($"no entiendo la hora \"{texto}\" de {campo}. Escribila como 07:30.");
                return null;
            }
            int? Duracion(string? texto, string campo)
            {
                if (HorasTexto.TryDuracion(texto, out var m)) return m;
                Error($"no entiendo \"{texto}\" en {campo}. Escribilo en horas, como 8 o 8:30.");
                return null;
            }
            int? Concepto(int? id) => id is int c && conceptos.Contains(c) ? c : null;

            var j = new Jornada { Orden = i + 1, DiasSemana = "0000000", EntradaMinima = f.EntradaMinima, Optativa = f.Optativa && !f.Compensable, Compensable = f.Compensable };
            if (Rotativo)
            {
                if (f.DiasCiclo is not (>= 1 and <= 366)) Error("indicá cuántos días seguidos dura (de 1 a 366).");
                j.DiasCiclo = f.DiasCiclo;
            }
            else
            {
                var dias = f.Dias.Where(d => d is >= 0 and <= 6).Distinct().ToList();
                if (dias.Count == 0) Error("marcá al menos un día de la semana.");
                foreach (var d in dias)
                {
                    if (diasUsados.TryGetValue(d, out var otra))
                        Error($"el {NombresDias[d].ToLowerInvariant()} ya está en la jornada {otra + 1}. Cada día va en una sola jornada.");
                    else diasUsados[d] = i;
                }
                j.DiasSemana = new string(Enumerable.Range(0, 7).Select(d => dias.Contains(d) ? '1' : '0').ToArray());
            }

            if (Tipo == TipoHorario.Flexible)
            {
                (j.Concepto1Id, j.Cantidad1) = (Concepto(f.Concepto1), Duracion(f.Cantidad1, "las primeras horas"));
                (j.Concepto2Id, j.Cantidad2) = (Concepto(f.Concepto2), Duracion(f.Cantidad2, "las horas siguientes"));
                (j.Concepto3Id, j.Cantidad3) = (Concepto(f.Concepto3), Duracion(f.Cantidad3, "el último tramo"));
                foreach (var (c, q, campo) in new[] { (j.Concepto1Id, j.Cantidad1, "las primeras horas"), (j.Concepto2Id, j.Cantidad2, "las horas siguientes"), (j.Concepto3Id, j.Cantidad3, "el último tramo") })
                {
                    if (c != null && q is not > 0) Error($"falta cuántas horas son en {campo}.");
                    if (c == null && q is > 0) Error($"falta elegir cómo se pagan {campo}.");
                }
                if (j.Concepto1Id == null && (j.Concepto2Id != null || j.Concepto3Id != null)) Error("empezá a cargar desde las primeras horas.");
                if (j.Cantidad1 + (j.Cantidad2 ?? 0) + (j.Cantidad3 ?? 0) > 24 * 60) Error("los tramos suman más de 24 horas.");
                if (j.Concepto1Id == null) { j.Cantidad1 = null; j.Cantidad2 = null; j.Cantidad3 = null; }
                if (j.Concepto2Id == null) j.Cantidad2 = null;
                if (j.Concepto3Id == null) j.Cantidad3 = null;
                j.EntradaTope = Hora(f.EntradaTope, "llegada tarde después de") + (f.EntradaTopeSiguiente ? 1440 : 0);
                j.CambioDia = Hora(f.CambioDia, "cambio de día") + (f.CambioDiaSiguiente ? 1440 : 0);
            }
            else
            {
                bool partido = Tipo == TipoHorario.Partido;
                var e1 = Hora(f.Entra1, "entrada");
                var s1 = HorasTexto.Despues(Hora(f.Sale1, "salida"), e1);
                var e2 = partido ? HorasTexto.Despues(Hora(f.Entra2, "vuelta"), s1) : null;
                var s2 = partido ? HorasTexto.Despues(Hora(f.Sale2, "salida final"), e2) : null;
                if ((e1 == null) != (s1 == null)) Error("hay que completar entrada y salida, o dejar las dos vacías si es franco.");
                if (e1 != null && s1 == e1) Error("la salida no puede ser igual a la entrada.");
                if (partido && e1 != null && (e2 == null || s2 == null)) Error("en un horario partido van dos tramos: entrada, salida, vuelta y salida final.");
                if (partido && e2 != null && e2 == s1) Error("la vuelta tiene que ser después de la primera salida. Si no hay corte, usá horario corrido.");
                if (partido && s2 != null && s2 == e2) Error("la salida final no puede ser igual a la vuelta.");
                var fin = s2 ?? s1;
                if (e1 != null && fin - e1 >= 1440) Error("la jornada dura 24 horas o más.");
                j.Entrada1 = e1; j.Salida1 = s1; j.Entrada2 = e2; j.Salida2 = s2;

                var ed = Hora(f.ExtrasDesde, "extras desde");
                var eh = Hora(f.ExtrasHasta, "extras hasta");
                j.VentanaDesde = e1 != null ? HorasTexto.Antes(ed, e1) : ed;
                j.VentanaHasta = HorasTexto.Despues(eh, fin ?? j.VentanaDesde);
                j.ConceptoAntesId = Concepto(f.ConceptoAntes);
                j.ConceptoDentroId = Concepto(f.ConceptoIntermedias);
                j.ConceptoDespuesId = Concepto(f.ConceptoDespues);

                if (!partido && e1 != null)
                {
                    var pd = HorasTexto.Despues(Hora(f.PausaDesde, "pausa desde"), e1);
                    var ph = HorasTexto.Despues(Hora(f.PausaHasta, "pausa hasta"), pd);
                    var pt = Duracion(f.PausaTiempo, "tiempo de pausa");
                    if ((pd == null) != (ph == null)) Error("para la pausa, completá desde y hasta qué hora se puede tomar.");
                    if (pd != null && (pd < e1 || ph > s1)) Error("la pausa tiene que estar dentro del horario.");
                    if (pd != null && pt is not > 0) Error("falta cuánto puede durar la pausa.");
                    if (pt is int t && pd != null && t > ph - pd) Error("la pausa dura más que la franja en la que se puede tomar.");
                    j.PausaDesde = pd; j.PausaHasta = ph; j.PausaMinutos = pd != null ? pt : null;
                }
            }
            resultado.Add(j);
        }
        if (Jornadas.Count == 0) ModelState.AddModelError("", "Agregá al menos una jornada.");
        if (Rotativo && resultado.Sum(j => j.DiasCiclo ?? 0) > 366) ModelState.AddModelError("", "El ciclo rotativo no puede durar más de un año.");
        return resultado;
    }
}
