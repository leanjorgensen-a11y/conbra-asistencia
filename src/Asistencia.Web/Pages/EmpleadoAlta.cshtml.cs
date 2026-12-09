using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages;

/// <summary>
/// Alta de un empleado desde el panel: datos, sector, horario y relojes donde va a fichar. Se enrola por legajo:
/// el numero de reloj es el legajo sin ceros adelante (legajo 03850 = numero 3850), como en Cronos.
/// Mientras convivan los sistemas se carga tambien en Cronos con el mismo legajo: la sincronizacion lo reconoce
/// por ese numero y no duplica a la persona. El horario asignado aca Cronos no lo cambia.
/// </summary>
public class EmpleadoAltaModel(AsistenciaContext db, Alcance alcance, Enrolamientos enrolamientos) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Falta el apellido."), StringLength(100)] public string Apellido { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Falta el nombre."), StringLength(100)] public string Nombre { get; set; } = "";
    [BindProperty, StringLength(20)] public string? Documento { get; set; }
    [BindProperty, Required(ErrorMessage = "Falta el legajo."), RegularExpression(@"^\s*0*[1-9][0-9]{0,5}\s*$", ErrorMessage = "El legajo tiene que ser un número (hasta 6 cifras).")]
    public string Legajo { get; set; } = "";
    [BindProperty, StringLength(20)] public string? Cuil { get; set; }
    [BindProperty] public DateOnly? FechaNacimiento { get; set; }
    [BindProperty, RegularExpression("^[FMX]$")] public string? Sexo { get; set; }
    [BindProperty, Required(ErrorMessage = "Elegí el sector.")] public int? SeccionId { get; set; }
    [BindProperty, Required(ErrorMessage = "Elegí la asignación.")] public int? AsignacionId { get; set; }
    [BindProperty, Required(ErrorMessage = "Elegí el horario.")] public int? HorarioId { get; set; }
    [BindProperty] public DateOnly FechaAlta { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [BindProperty] public bool CalculaExtras { get; set; } = true;
    [BindProperty] public bool SabadoIngles { get; set; } = true;
    [BindProperty] public List<int> Relojes { get; set; } = [];
    /// <summary>No usa reloj: se guarda con numero de reloj negativo (nunca coincide con una fichada) y sin relojes.</summary>
    [BindProperty] public bool NoFicha { get; set; }
    [BindProperty] public string Modalidad { get; set; } = ModalidadContrato.Prueba;
    [BindProperty] public DateOnly? FinContrato { get; set; }
    [BindProperty] public string? MotivoEventual { get; set; }

    public List<Seccion> Secciones { get; private set; } = [];
    public List<Asignacion> Asignaciones { get; private set; } = [];
    public List<Horario> Horarios { get; private set; } = [];
    public List<Reloj> RelojesActivos { get; private set; } = [];
    public int NumeroSugerido { get; private set; }
    /// <summary>Formato de los legajos de Cronos: 5 cifras con ceros adelante.</summary>
    public static string FormatoLegajo(int numero) => numero.ToString("D5");
    /// <summary>Sector -> relojes que mas usa (JSON para preseleccionarlos en el formulario).</summary>
    public string RelojesPorSector { get; private set; } = "{}";

    public async Task OnGetAsync()
    {
        await CargarAsync();
        Legajo = FormatoLegajo(NumeroSugerido);
    }

    /// <summary>
    /// Codigo de barras del DNI leido con el lector (que escribe como un teclado): devuelve los datos para completar el
    /// formulario y avisa si la persona ya esta cargada.
    /// </summary>
    public async Task<IActionResult> OnPostDniAsync(string? codigo)
    {
        if (CodigoDni.Leer(codigo) is not { } d)
            return new JsonResult(new { error = "No se pudo leer el DNI. Probá de nuevo o cargá los datos a mano." });
        return new JsonResult(new
        {
            d.Apellido, d.Nombre, d.Sexo, d.Documento, d.Cuil, nacimiento = d.Nacimiento?.ToString("yyyy-MM-dd"),
            aviso = await YaCargadoAsync(d.Documento),
        });
    }

    /// <summary>Aviso si ya hay alguien con ese documento (activo o de baja); null si no.</summary>
    private async Task<string?> YaCargadoAsync(string? documento)
    {
        var dni = Digitos(documento);
        if (dni == null) return null;
        var otro = await db.Empleados.AsNoTracking().Where(e => e.Documento != null && (e.Documento == dni || e.Documento.Replace(".", "") == dni))
            .OrderByDescending(e => e.Activo).FirstOrDefaultAsync();
        if (otro == null) return null;
        return otro.Activo
            ? $"Ya está cargado y activo: {otro.Apellido}, {otro.Nombre}, legajo {otro.Legajo}."
            : $"Ya estuvo en la empresa: {otro.Apellido}, {otro.Nombre}, legajo {otro.Legajo}{(otro.FechaBaja is DateOnly b ? $", baja el {b:dd/MM/yyyy}" : "")}. Si vuelve, conviene reactivarlo desde su ficha.";
    }

    private static string? Digitos(string? s)
    {
        var d = new string((s ?? "").Where(char.IsDigit).ToArray()).TrimStart('0');
        return d.Length >= 6 ? d : null;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        int numero = int.TryParse(Legajo?.Trim(), out var n) ? n : 0;
        if (numero > 0)
        {
            var legajo = FormatoLegajo(numero);
            if (await enrolamientos.NumeroUsadoAsync(numero) is string usado) ModelState.AddModelError(nameof(Legajo), usado);
            else if (NoFicha && await db.Empleados.AnyAsync(e => e.NumeroReloj == -numero)) ModelState.AddModelError(nameof(Legajo), "Ese legajo ya está cargado.");
            else if (await db.Empleados.AnyAsync(e => e.Legajo == legajo))
                ModelState.AddModelError(nameof(Legajo), $"Ya hay una persona con el legajo {legajo}.");
        }
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        if (FechaNacimiento is DateOnly fn && (fn > hoy.AddYears(-14) || fn < hoy.AddYears(-100))) ModelState.AddModelError(nameof(FechaNacimiento), "Revisá la fecha de nacimiento.");
        if (Digitos(Documento) is string dni && await db.Empleados.AnyAsync(e => e.Activo && e.Documento != null && (e.Documento == dni || e.Documento.Replace(".", "") == dni)))
            ModelState.AddModelError(nameof(Documento), await YaCargadoAsync(dni) ?? "Ya hay una persona activa con ese documento.");
        if (Limpio(Cuil) is string c)
        {
            var dc = new string(c.Where(char.IsDigit).ToArray());
            if (dc.Length != 11 || !EmpleadoModel.CuilValido(dc)) ModelState.AddModelError(nameof(Cuil), "El CUIL no es válido (11 números, por ejemplo 20-12345678-9).");
            else Cuil = $"{dc[..2]}-{dc[2..10]}-{dc[10]}";
        }
        if (FechaAlta > DateOnly.FromDateTime(DateTime.Today).AddDays(60)) ModelState.AddModelError(nameof(FechaAlta), "La fecha de alta es muy lejana.");
        if (Servicios.Contratos.Validar(Modalidad, FechaAlta, FinContrato) is string errorContrato) ModelState.AddModelError(nameof(FinContrato), errorContrato);
        if (Relojes.Count == 0 && !NoFicha) ModelState.AddModelError(nameof(Relojes), "Elegí al menos un reloj donde va a fichar (o marcá que no ficha).");
        if (SeccionId is int s && !await db.Secciones.AnyAsync(x => x.Id == s && !x.EsBaja)) ModelState.AddModelError(nameof(SeccionId), "Elegí un sector válido.");
        if ((AsignacionId is int asig && !await db.Asignaciones.AnyAsync(x => x.Id == asig && x.Activa)) || !await alcance.PuedeAsignarAAsync(AsignacionId))
            ModelState.AddModelError(nameof(AsignacionId), "Elegí una asignación válida (de las que tenés permitidas).");
        if (HorarioId is int h && !await db.Horarios.AnyAsync(x => x.Id == h && x.Activo)) ModelState.AddModelError(nameof(HorarioId), "Elegí un horario válido.");
        if (!ModelState.IsValid) { await CargarAsync(); return Page(); }

        var ahora = DateTime.UtcNow;
        var e = new Empleado
        {
            NumeroReloj = NoFicha ? -numero : numero, NoFicha = NoFicha, Apellido = Apellido.Trim().ToUpperInvariant(), Nombre = Nombre.Trim().ToUpperInvariant(),
            Documento = Digitos(Documento) ?? Limpio(Documento), FechaNacimiento = FechaNacimiento, Sexo = Limpio(Sexo), Legajo = FormatoLegajo(numero), Cuil = Limpio(Cuil), FechaAlta = FechaAlta, FechaIngreso = FechaAlta, SeccionId = SeccionId, AsignacionId = AsignacionId,
            CalculaExtras = CalculaExtras, SabadoIngles = SabadoIngles, Activo = true,
            EstadoCambiadoPor = alcance.NombreUsuario, EstadoCambiadoEn = ahora, CreadoEn = ahora, ActualizadoEn = ahora,
        };
        db.Empleados.Add(e);
        Traslados.PeriodoInicial(db, e, FechaAlta, alcance.NombreUsuario);
        db.EmpleadoHorarios.Add(new EmpleadoHorario
        {
            Empleado = e, HorarioId = HorarioId!.Value, VigenteDesde = FechaAlta,
            Usuario = alcance.NombreUsuario, CreadoEn = ahora, Observacion = "Alta desde el panel",
        });
        db.Contratos.Add(new Contrato
        {
            Empleado = e, Modalidad = Modalidad, Inicio = FechaAlta, Fin = Modalidad == ModalidadContrato.Indeterminado ? null : FinContrato,
            MotivoEventual = Modalidad == ModalidadContrato.Eventual ? Limpio(MotivoEventual) : null, CreadoPor = alcance.NombreUsuario, CreadoEn = ahora,
        });
        var validos = NoFicha ? [] : await db.Relojes.Where(r => r.Activo && Relojes.Contains(r.Id)).Select(r => r.Id).ToListAsync();
        foreach (var r in validos)
            db.EmpleadoRelojes.Add(new EmpleadoReloj { Empleado = e, RelojId = r, PedidoEn = DateTime.Now, PedidoPor = alcance.NombreUsuario });
        await db.SaveChangesAsync();
        if (NoFicha)
        {
            TempData["Mensaje"] = $"Listo: se dio de alta a {e.Apellido}, {e.Nombre}, legajo {e.Legajo}. No ficha: no se le controla la asistencia.";
            return RedirectToPage("/Empleado", new { id = e.Id });
        }
        TempData["Mensaje"] = $"Listo: se dio de alta a {e.Apellido}, {e.Nombre}, legajo {e.Legajo}. Falta enrolarlo en los relojes con el número {e.NumeroReloj}.";
        return RedirectToPage("/Enrolamiento", new { id = e.Id });
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private async Task CargarAsync()
    {
        Secciones = await db.Secciones.AsNoTracking().Where(s => !s.EsBaja).OrderBy(s => s.Descripcion).ToListAsync();
        Asignaciones = (await alcance.AsignacionesPermitidasAsync()).OrderBy(a => a.Nombre).ToList();
        Horarios = await alcance.HorariosAsync(AsignacionId); // los de la asignacion elegida o, si no, los del filtro de arriba
        RelojesActivos = await db.Relojes.AsNoTracking().Where(r => r.Activo).OrderBy(r => r.Nombre).ToListAsync();
        NumeroSugerido = await enrolamientos.NumeroSugeridoAsync();
        RelojesPorSector = JsonSerializer.Serialize(await enrolamientos.RelojesPorSectorAsync());
    }
}
