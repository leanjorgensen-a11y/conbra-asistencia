using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages.Configuracion;

public partial class GeneralModel(ConfiguracionSistema configuracion, Alcance alcance, AsistenciaContext db) : PageModel
{
    [BindProperty, Required(ErrorMessage = "El nombre del sistema es obligatorio."), StringLength(40)] public string NombreProducto { get; set; } = "";
    [BindProperty, StringLength(60)] public string? NombreEmpresa { get; set; }
    [BindProperty] public string ColorPrincipal { get; set; } = "#4338ca";
    [BindProperty] public IFormFile? Logo { get; set; }
    [BindProperty] public bool QuitarLogo { get; set; }
    [BindProperty] public IFormFile? Imagen { get; set; }
    [BindProperty] public bool QuitarImagen { get; set; }
    [BindProperty] public IFormFile? Portada { get; set; }
    [BindProperty] public bool QuitarPortada { get; set; }

    [BindProperty, Range(0, 30, ErrorMessage = "Entre 0 y 30 minutos.")] public int MinutosDuplicado { get; set; }
    [BindProperty] public TimeOnly AlmuerzoDesde { get; set; }
    [BindProperty] public TimeOnly AlmuerzoHasta { get; set; }
    [BindProperty, Range(15, 240, ErrorMessage = "Entre 15 y 240 minutos.")] public int AlmuerzoMaxMinutos { get; set; }
    [BindProperty, Range(6, 720, ErrorMessage = "Entre 6 y 720 horas.")] public int HorasRelojSinDatos { get; set; }
    [BindProperty, Range(1, 36, ErrorMessage = "Entre 1 y 36 meses.")] public int MesesSinActividad { get; set; }
    [BindProperty, Range(1, 60, ErrorMessage = "Entre 1 y 60 días.")] public int DiasPosibleBaja { get; set; }
    [BindProperty, Range(8, 24, ErrorMessage = "Entre 8 y 24 horas.")] public int MaxHorasTurno { get; set; }
    [BindProperty, Range(2, 12, ErrorMessage = "Entre 2 y 12 horas.")] public int HorasEntreJornadas { get; set; }
    [BindProperty, Range(6, 24, ErrorMessage = "Entre 6 y 24 horas.")] public int HorasTurnoLargo { get; set; }
    [BindProperty, Range(0, 120, ErrorMessage = "Entre 0 y 120 minutos.")] public int ToleranciaEntradaMinutos { get; set; }
    [BindProperty] public DateOnly? SaldoHorasDesde { get; set; }
    [BindProperty, Range(0, 60, ErrorMessage = "Entre 0 y 60 minutos.")] public int ToleranciaFaltanteMinutos { get; set; }
    [BindProperty] public int UnidadDeudaMinutos { get; set; }
    [BindProperty, Range(1, 28, ErrorMessage = "Entre el 1 y el 28.")] public int InicioPeriodoLiquidacion { get; set; }
    [BindProperty, Range(0, 120, ErrorMessage = "Entre 0 y 120 minutos.")] public int TramoMinimoMinutos { get; set; }
    [BindProperty] public TimeOnly FinTurnoNoche { get; set; }
    [BindProperty, StringLength(200)] public string? SiglasMotivos { get; set; }
    [BindProperty, Range(0, 12, ErrorMessage = "Entre 0 y 12 horas.")] public int HorasJornadaConDescanso { get; set; }
    [BindProperty, Range(0, 240, ErrorMessage = "Entre 0 y 240 minutos.")] public int LactanciaMinutosPorJornada { get; set; }
    [BindProperty, Range(1, 36, ErrorMessage = "Entre 1 y 36 meses.")] public int LactanciaMeses { get; set; }
    [BindProperty, Range(0, 120, ErrorMessage = "Entre 0 y 120 minutos.")] public int DescansoIncluidoMinutos { get; set; }
    [BindProperty, Range(0, 240, ErrorMessage = "Entre 0 y 240 minutos.")] public int ExtrasMinimoMinutos { get; set; }
    [BindProperty, Range(0, 16, ErrorMessage = "Entre 0 y 16 horas.")] public int ExtrasMaximoHoras { get; set; }
    [BindProperty] public TimeOnly SabadoInglesDesde { get; set; }
    [BindProperty] public bool DomingoAl100 { get; set; }
    [BindProperty] public bool SabadoInglesTodoAl100 { get; set; }
    [BindProperty] public string? ConceptoDiaSinHorario { get; set; }
    [BindProperty] public TimeOnly NocturnasDesde { get; set; }
    [BindProperty] public TimeOnly NocturnasHasta { get; set; }
    [BindProperty] public int NocturnasUnidadMinutos { get; set; }
    [BindProperty, Range(0, 59, ErrorMessage = "Entre 0 y 59 minutos.")] public int NocturnasToleranciaMinutos { get; set; }
    public List<Concepto> ConceptosHoras { get; private set; } = [];

    public bool TieneLogo { get; private set; }
    public bool TieneImagen { get; private set; }
    public bool TienePortada { get; private set; }

    public async Task OnGetAsync()
    {
        var c = await configuracion.ObtenerAsync();
        NombreProducto = c.NombreProducto;
        NombreEmpresa = c.NombreEmpresa;
        ColorPrincipal = c.ColorPrincipal;
        MinutosDuplicado = c.MinutosDuplicado;
        AlmuerzoDesde = TimeOnly.FromTimeSpan(c.AlmuerzoDesde);
        AlmuerzoHasta = TimeOnly.FromTimeSpan(c.AlmuerzoHasta);
        AlmuerzoMaxMinutos = c.AlmuerzoMaxMinutos;
        HorasRelojSinDatos = c.HorasRelojSinDatos;
        MesesSinActividad = c.MesesSinActividad;
        DiasPosibleBaja = c.DiasPosibleBaja;
        MaxHorasTurno = c.MaxHorasTurno;
        HorasEntreJornadas = c.HorasEntreJornadas;
        HorasTurnoLargo = c.HorasTurnoLargo;
        ToleranciaEntradaMinutos = c.ToleranciaEntradaMinutos;
        SaldoHorasDesde = c.SaldoHorasDesde;
        ToleranciaFaltanteMinutos = c.ToleranciaFaltanteMinutos;
        UnidadDeudaMinutos = c.UnidadDeudaMinutos;
        InicioPeriodoLiquidacion = c.InicioPeriodoLiquidacion;
        TramoMinimoMinutos = c.TramoMinimoMinutos;
        FinTurnoNoche = TimeOnly.FromTimeSpan(c.FinTurnoNoche);
        SiglasMotivos = c.SiglasMotivos;
        HorasJornadaConDescanso = c.HorasJornadaConDescanso;
        LactanciaMinutosPorJornada = c.LactanciaMinutosPorJornada;
        LactanciaMeses = c.LactanciaMeses;
        DescansoIncluidoMinutos = c.DescansoIncluidoMinutos;
        ExtrasMinimoMinutos = c.ExtrasMinimoMinutos;
        ExtrasMaximoHoras = c.ExtrasMaximoHoras;
        SabadoInglesDesde = TimeOnly.FromTimeSpan(c.SabadoInglesDesde);
        DomingoAl100 = c.DomingoAl100;
        SabadoInglesTodoAl100 = c.SabadoInglesTodoAl100;
        ConceptoDiaSinHorario = c.ConceptoDiaSinHorario;
        NocturnasDesde = TimeOnly.FromTimeSpan(c.NocturnasDesde);
        NocturnasHasta = TimeOnly.FromTimeSpan(c.NocturnasHasta);
        NocturnasUnidadMinutos = c.NocturnasUnidadMinutos;
        NocturnasToleranciaMinutos = c.NocturnasToleranciaMinutos;
        await CargarConceptosAsync();
        TieneLogo = c.LogoBase64 != null;
        TieneImagen = c.ImagenBase64 != null;
        TienePortada = c.PortadaBase64 != null;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var actual = await configuracion.ObtenerAsync();
        TieneLogo = actual.LogoBase64 != null;
        TieneImagen = actual.ImagenBase64 != null;
        TienePortada = actual.PortadaBase64 != null;
        await CargarConceptosAsync();
        if (!ConceptosHoras.Any(x => x.Codigo == ConceptoDiaSinHorario)) ConceptoDiaSinHorario = ValoresConfiguracion.SinConcepto;
        if (!ColorHex().IsMatch(ColorPrincipal ?? "")) ModelState.AddModelError(nameof(ColorPrincipal), "Color invalido.");
        if (HorasTurnoLargo > MaxHorasTurno) ModelState.AddModelError(nameof(HorasTurnoLargo), "El aviso de turno largo no puede superar la duración máxima de un turno.");
        if (NocturnasUnidadMinutos is not (1 or 15 or 30 or 60)) NocturnasUnidadMinutos = 60;
        if (UnidadDeudaMinutos is not (1 or 15 or 30 or 60)) UnidadDeudaMinutos = 30;
        if (NocturnasToleranciaMinutos >= NocturnasUnidadMinutos && NocturnasUnidadMinutos > 1)
            ModelState.AddModelError(nameof(NocturnasToleranciaMinutos), $"La tolerancia tiene que ser menor que {NocturnasUnidadMinutos} minutos.");
        if (NocturnasDesde == NocturnasHasta) ModelState.AddModelError(nameof(NocturnasHasta), "La franja nocturna tiene que empezar y terminar a distinta hora.");
        if (AlmuerzoHasta <= AlmuerzoDesde) ModelState.AddModelError(nameof(AlmuerzoHasta), "La franja del almuerzo tiene que terminar después de empezar.");
        var (logoTipo, logoBase64) = await LeerImagenAsync(Logo, nameof(Logo), "El logo", 300);
        var (imagenTipo, imagenBase64) = await LeerImagenAsync(Imagen, nameof(Imagen), "La imagen institucional", 1024);
        var (portadaTipo, portadaBase64) = await LeerImagenAsync(Portada, nameof(Portada), "La imagen de portada", 2048);
        if (!ModelState.IsValid) return Page();

        var valores = new Dictionary<string, string?>
        {
            [nameof(ValoresConfiguracion.NombreProducto)] = NombreProducto.Trim(),
            [nameof(ValoresConfiguracion.NombreEmpresa)] = NombreEmpresa?.Trim(),
            [nameof(ValoresConfiguracion.ColorPrincipal)] = ColorPrincipal,
            [nameof(ValoresConfiguracion.MinutosDuplicado)] = MinutosDuplicado.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.AlmuerzoDesde)] = AlmuerzoDesde.ToString("HH:mm", CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.AlmuerzoHasta)] = AlmuerzoHasta.ToString("HH:mm", CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.AlmuerzoMaxMinutos)] = AlmuerzoMaxMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.HorasRelojSinDatos)] = HorasRelojSinDatos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.MesesSinActividad)] = MesesSinActividad.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.DiasPosibleBaja)] = DiasPosibleBaja.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.MaxHorasTurno)] = MaxHorasTurno.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.HorasEntreJornadas)] = HorasEntreJornadas.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.HorasTurnoLargo)] = HorasTurnoLargo.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.ToleranciaEntradaMinutos)] = ToleranciaEntradaMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.SaldoHorasDesde)] = SaldoHorasDesde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-",
            [nameof(ValoresConfiguracion.ToleranciaFaltanteMinutos)] = ToleranciaFaltanteMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.UnidadDeudaMinutos)] = UnidadDeudaMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.InicioPeriodoLiquidacion)] = InicioPeriodoLiquidacion.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.TramoMinimoMinutos)] = TramoMinimoMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.FinTurnoNoche)] = FinTurnoNoche.ToString("HH:mm", CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.SiglasMotivos)] = string.Join(", ", Textos.LeerSiglas(SiglasMotivos)),
            [nameof(ValoresConfiguracion.HorasJornadaConDescanso)] = HorasJornadaConDescanso.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.LactanciaMinutosPorJornada)] = LactanciaMinutosPorJornada.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.LactanciaMeses)] = LactanciaMeses.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.DescansoIncluidoMinutos)] = DescansoIncluidoMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.ExtrasMinimoMinutos)] = ExtrasMinimoMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.ExtrasMaximoHoras)] = ExtrasMaximoHoras.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.SabadoInglesDesde)] = SabadoInglesDesde.ToString("HH:mm", CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.DomingoAl100)] = DomingoAl100 ? "S" : "N",
            [nameof(ValoresConfiguracion.SabadoInglesTodoAl100)] = SabadoInglesTodoAl100 ? "S" : "N",
            [nameof(ValoresConfiguracion.ConceptoDiaSinHorario)] = ConceptoDiaSinHorario,
            [nameof(ValoresConfiguracion.NocturnasDesde)] = NocturnasDesde.ToString("HH:mm", CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.NocturnasHasta)] = NocturnasHasta.ToString("HH:mm", CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.NocturnasUnidadMinutos)] = NocturnasUnidadMinutos.ToString(CultureInfo.InvariantCulture),
            [nameof(ValoresConfiguracion.NocturnasToleranciaMinutos)] = (NocturnasUnidadMinutos == 1 ? 0 : NocturnasToleranciaMinutos).ToString(CultureInfo.InvariantCulture),
        };
        if (logoBase64 != null)
        {
            valores[nameof(ValoresConfiguracion.LogoTipo)] = logoTipo;
            valores[nameof(ValoresConfiguracion.LogoBase64)] = logoBase64;
        }
        else if (QuitarLogo)
        {
            valores[nameof(ValoresConfiguracion.LogoTipo)] = null;
            valores[nameof(ValoresConfiguracion.LogoBase64)] = null;
        }
        if (imagenBase64 != null)
        {
            valores[nameof(ValoresConfiguracion.ImagenTipo)] = imagenTipo;
            valores[nameof(ValoresConfiguracion.ImagenBase64)] = imagenBase64;
        }
        else if (QuitarImagen)
        {
            valores[nameof(ValoresConfiguracion.ImagenTipo)] = null;
            valores[nameof(ValoresConfiguracion.ImagenBase64)] = null;
        }
        if (portadaBase64 != null)
        {
            valores[nameof(ValoresConfiguracion.PortadaTipo)] = portadaTipo;
            valores[nameof(ValoresConfiguracion.PortadaBase64)] = portadaBase64;
        }
        else if (QuitarPortada)
        {
            valores[nameof(ValoresConfiguracion.PortadaTipo)] = null;
            valores[nameof(ValoresConfiguracion.PortadaBase64)] = null;
        }
        await configuracion.GuardarAsync(valores, alcance.NombreUsuario);
        TempData["Mensaje"] = "Listo: se guardó la configuración.";
        return RedirectToPage();
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorHex();

    private async Task CargarConceptosAsync() =>
        ConceptosHoras = await db.Conceptos.AsNoTracking().Where(x => x.Codigo.StartsWith("hEx")).OrderBy(x => x.Id).ToListAsync();

    /// <summary>Lee una imagen subida (PNG o JPG, hasta maxKb). Si no es valida deja el error en el formulario.</summary>
    private async Task<(string? Tipo, string? Base64)> LeerImagenAsync(IFormFile? archivo, string campo, string nombre, int maxKb)
    {
        if (archivo is not { Length: > 0 }) return (null, null);
        if (archivo.ContentType is not ("image/png" or "image/jpeg"))
        {
            ModelState.AddModelError(campo, $"{nombre} tiene que ser una imagen PNG o JPG.");
            return (null, null);
        }
        if (archivo.Length > maxKb * 1024)
        {
            ModelState.AddModelError(campo, $"{nombre} no puede pesar más de {(maxKb >= 1024 ? maxKb / 1024 + " MB" : maxKb + " KB")}.");
            return (null, null);
        }
        using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms);
        return (archivo.ContentType, Convert.ToBase64String(ms.ToArray()));
    }
}
