using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Carga;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages;

public class EmpleadoModel(AsistenciaContext db, Alcance alcance, IAuthorizationService autorizacion, Bajas bajas, LiquidacionHoras liquidacion,
    Servicios.Vacaciones vacaciones, Servicios.Contratos contratos, Traslados traslados, ConfiguracionSistema configuracionSistema) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    [BindProperty(SupportsGet = true)] public string? Mes { get; set; }
    /// <summary>Pantalla a la que se vuelve despues de cargar algo (por ejemplo, Asistencia del dia).</summary>
    [BindProperty(SupportsGet = true)] public string? VolverA { get; set; }

    public Empleado Empleado { get; private set; } = null!;
    public DateOnly Desde { get; private set; }
    public DateOnly Hasta { get; private set; }
    public List<FilaDia> Dias { get; private set; } = [];
    /// <summary>Horas a liquidar de cada dia (normales, extras al 50, al 100...).</summary>
    public Dictionary<DateOnly, HorasDia> Horas { get; private set; } = [];
    /// <summary>Saldo de horas de cada dia (teorico, trabajado, deuda). Vacio si el saldo no corre en este mes.</summary>
    public Dictionary<DateOnly, DiaSaldo> Saldos { get; private set; } = [];
    public DateOnly? SaldoDesde { get; private set; }
    public string ConceptosNombre(int id) => liquidacion.Conceptos.FirstOrDefault(c => c.Id == id)?.Etiqueta ?? "";
    public List<Concepto> ConceptosDelMes { get; private set; } = [];
    public List<FichadaAjuste> Ajustes { get; private set; } = [];
    public List<NovedadHoraria> NovedadesHorarias { get; private set; } = [];
    public List<Justificacion> Justificaciones { get; private set; } = [];
    public List<Novedad> Licencias { get; private set; } = [];
    /// <summary>Comprobantes de las novedades del mes (sin el contenido): novedad -> adjuntos.</summary>
    public Dictionary<int, List<(int Id, string Nombre)>> ComprobantesPorNovedad { get; private set; } = [];
    /// <summary>Quien cargo, corrigio o anulo cada novedad del mes y cuando, en orden.</summary>
    public Dictionary<int, List<string>> HistorialPorNovedad { get; private set; } = [];
    public List<EmpleadoHorario> HistorialHorarios { get; private set; } = [];
    public List<Horario> Horarios { get; private set; } = [];
    public List<Seccion> Secciones { get; private set; } = [];
    public List<Asignacion> Asignaciones { get; private set; } = [];
    /// <summary>Por donde paso (Central, Sucursales...), del mas reciente al mas viejo.</summary>
    public List<EmpleadoAsignacion> HistorialAsignaciones { get; private set; } = [];
    /// <summary>Por que sectores paso, del mas reciente al mas viejo (vacio si nunca se cambio desde aca).</summary>
    public List<EmpleadoSector> HistorialSectores { get; private set; } = [];
    /// <summary>Horarios de todas las asignaciones, para elegir el del destino en un traslado.</summary>
    public List<Horario> HorariosTraslado { get; private set; } = [];
    /// <summary>Resumen para la ficha: dias de vacaciones disponibles, contrato vigente y relojes donde esta enrolado.</summary>
    public int? VacacionesDisponibles { get; private set; }
    public FilaContrato? ContratoVigente { get; private set; }
    public List<EmpleadoReloj> Relojes { get; private set; } = [];
    /// <summary>Con que ficha (cara, huella, tarjeta, clave), segun lo guardado en Asis.</summary>
    public HashSet<string> Metodos { get; private set; } = [];
    /// <summary>Sanciones vigentes del ultimo año por tipo (solo RRHH) y cuantas faltan firmar.</summary>
    public Dictionary<string, int> SancionesUltimoAnio { get; private set; } = [];
    public int SancionesSinFirma { get; private set; }
    public bool PuedeCorregir { get; private set; }
    public bool PuedeNovedades { get; private set; }
    /// <summary>Bloqueo en los relojes vigente o por empezar, cargado desde la ficha.</summary>
    public EmpleadoBloqueo? Bloqueo { get; private set; }
    /// <summary>Lactancia vigente o por empezar (reduccion de jornada).</summary>
    public EmpleadoReduccion? Lactancia { get; private set; }
    /// <summary>Lo que se propone al cargar una lactancia: cuanto dura y cuanto reduce (Configuracion > General).</summary>
    public int LactanciaMeses { get; private set; } = 12;
    public int LactanciaMinutos { get; private set; } = 60;
    /// <summary>Suspension (sancion) vigente o por empezar: mientras dura, el conector la bloquea en los relojes.</summary>
    public Sancion? Suspension { get; private set; }
    /// <summary>Relojes donde esta enrolada (ultima lectura de cada reloj) y desde cuando esta bloqueada en cada uno.</summary>
    public List<(string Reloj, DateTime? BloqueadoEn)> EstadoRelojes { get; private set; } = [];
    /// <summary>Numero de su tarjeta segun Asis (null = no tiene).</summary>
    public uint? Tarjeta { get; private set; }
    /// <summary>Ultimo pedido de tarjeta en cada reloj (pendientes y los del ultimo mes).</summary>
    public List<RelojTarjeta> PedidosTarjeta { get; private set; } = [];
    /// <summary>Relojes donde se le puede grabar la tarjeta; Marcado = esta enrolada o pedida en la orden de enrolamiento.</summary>
    public List<(int Id, string Nombre, bool Marcado)> RelojesTarjeta { get; private set; } = [];

    // Formularios
    public sealed class AltaFichada
    {
        [Required] public DateOnly Fecha { get; set; }
        [Required] public TimeOnly Hora { get; set; }
        [Required(ErrorMessage = "El motivo es obligatorio."), StringLength(200)] public string Motivo { get; set; } = "";
    }
    public sealed class NuevaNovedad
    {
        [Required] public DateOnly Fecha { get; set; }
        [Required] public TimeOnly Desde { get; set; }
        [Required] public TimeOnly Hasta { get; set; }
        [Required(ErrorMessage = "Elegir la justificacion.")] public int? JustificacionId { get; set; }
        [StringLength(200)] public string? Observacion { get; set; }
    }

    public sealed class NuevaLicencia
    {
        [Required(ErrorMessage = "Elegir el motivo.")] public int? JustificacionId { get; set; }
        public DateOnly? Desde { get; set; }
        public DateOnly? Hasta { get; set; }
        /// <summary>Dias sueltos elegidos en la grilla. Si vienen, reemplazan a Desde/Hasta.</summary>
        public List<DateOnly> Fechas { get; set; } = [];
        public bool SoloHabiles { get; set; }
        [StringLength(200)] public string? Observacion { get; set; }
        /// <summary>Confirmado: si se superpone con otra novedad, esa se corta en esos dias (la nueva manda).</summary>
        public bool Reemplazar { get; set; }
    }

    /// <summary>Rangos de una carga: los dias sueltos (agrupando los consecutivos) o desde/hasta.</summary>
    private static List<(DateOnly Desde, DateOnly Hasta)> Rangos(IEnumerable<DateOnly> fechas, DateOnly? desde, DateOnly? hasta)
    {
        var rangos = new List<(DateOnly Desde, DateOnly Hasta)>();
        foreach (var f in fechas.Distinct().Order())
        {
            if (rangos.Count > 0 && rangos[^1].Hasta.AddDays(1) == f) rangos[^1] = (rangos[^1].Desde, f);
            else rangos.Add((f, f));
        }
        if (rangos.Count == 0 && desde is DateOnly d && hasta is DateOnly h && h >= d) rangos.Add((d, h));
        return rangos;
    }

    /// <summary>Novedades vigentes de esta persona que pisan esos dias.</summary>
    private async Task<List<Novedad>> SuperpuestasAsync(List<(DateOnly Desde, DateOnly Hasta)> rangos)
    {
        var lista = await db.Novedades.Include(n => n.Justificacion)
            .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Empleados.Any(e => e.Id == Id)).ToListAsync();
        return lista.Where(n => rangos.Any(r => n.Desde <= r.Hasta && n.Hasta >= r.Desde)).OrderBy(n => n.Desde).ToList();
    }

    /// <summary>Para avisar antes de guardar: con que novedades se superpone la que se esta cargando.</summary>
    public async Task<IActionResult> OnGetSuperposicionesAsync(DateOnly? desde, DateOnly? hasta, List<DateOnly> fechas)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        var lista = await SuperpuestasAsync(Rangos(fechas, desde, hasta));
        var conVacaciones = (await db.VacacionPeriodos.Where(p => p.AnuladoEn == null && p.NovedadId != null).Select(p => p.NovedadId!.Value).ToListAsync()).ToHashSet();
        return new JsonResult(lista.Select(n => new
        {
            motivo = EstadoDia.Capitalizar(n.Justificacion?.Descripcion ?? n.Descripcion), desde = n.Desde.ToString("dd/MM/yyyy"),
            hasta = n.Hasta.ToString("dd/MM/yyyy"), vacaciones = conVacaciones.Contains(n.Id),
        }));
    }

    /// <summary>
    /// Corta una novedad para dejarle lugar a otra en esos dias: si la cubre entera se anula; si queda en el medio,
    /// se parte en dos (antes y despues). Si era de Cronos, Cronos ya no la cambia. Queda anotado quien y por que.
    /// </summary>
    private async Task CortarAsync(int novedadId, DateOnly desde, DateOnly hasta, string motivoNuevo)
    {
        var n = await NovedadDeEsteEmpleadoAsync(novedadId);
        if (n == null) return;
        var nota = $"Cortada por {EstadoDia.Capitalizar(motivoNuevo)} {Rango(desde, hasta)} ({alcance.NombreUsuario}, {DateTime.Now:dd/MM/yyyy}).";
        string Anotar(string? obs) => (obs == null ? nota : $"{obs} {nota}") is var t && t.Length > 200 ? t[..200] : t;
        if (n.Desde >= desde && n.Hasta <= hasta)
        {
            n.AnuladaEn = DateTime.UtcNow; n.AnuladaPor = alcance.NombreUsuario; n.Observacion = Anotar(n.Observacion);
            return;
        }
        if (n.Desde < desde && n.Hasta > hasta)
            db.Novedades.Add(new Novedad
            {
                Tipo = n.Tipo, Descripcion = n.Descripcion, Desde = hasta.AddDays(1), Hasta = n.Hasta, DiasSemana = n.DiasSemana,
                HorarioId = n.HorarioId, JustificacionId = n.JustificacionId, Observacion = Anotar(n.Observacion),
                Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow, SincronizaCronos = false, Empleados = n.Empleados.ToList(),
            });
        if (n.Desde < desde) n.Hasta = desde.AddDays(-1); else n.Desde = hasta.AddDays(1);
        n.Observacion = Anotar(n.Observacion);
    }

    public async Task<IActionResult> OnPostAgregarLicenciaAsync([FromForm] NuevaLicencia lic, IFormFile? comprobante)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        var (adjunto, errorAdjunto) = await Comprobantes.LeerAsync(comprobante, alcance.NombreUsuario);
        if (errorAdjunto != null) return Volver(error: errorAdjunto);
        if (lic.JustificacionId == null) return Volver(error: "Para cargar una novedad hay que elegir el motivo.");
        // Rangos a cargar: los dias sueltos elegidos en la grilla (agrupando los consecutivos) o desde/hasta.
        var rangos = new List<(DateOnly Desde, DateOnly Hasta)>();
        if (lic.Fechas.Count > 0)
            foreach (var f in lic.Fechas.Distinct().Order())
            {
                if (rangos.Count > 0 && rangos[^1].Hasta.AddDays(1) == f) rangos[^1] = (rangos[^1].Desde, f);
                else rangos.Add((f, f));
            }
        else if (lic.Desde is DateOnly d && lic.Hasta is DateOnly h)
        {
            if (h < d) return Volver(error: "La fecha 'hasta' no puede ser anterior a 'desde'.");
            rangos.Add((d, h));
        }
        else return Volver(error: "Para cargar una novedad hay que completar desde y hasta.");
        if (rangos.Any(r => r.Hasta.DayNumber - r.Desde.DayNumber > 365)) return Volver(error: "Una novedad no puede durar más de un año.");
        var motivo = await db.Justificaciones.FindAsync(lic.JustificacionId);
        if (motivo == null) return Volver(error: "El motivo elegido no existe.");
        // Dos novedades en el mismo dia no se dejan pasar sin querer: hay que confirmar, y la anterior se corta.
        var superpuestas = await SuperpuestasAsync(rangos);
        if (superpuestas.Count > 0)
        {
            var ids = superpuestas.Select(n => (int?)n.Id).ToList();
            if (await db.VacacionPeriodos.AnyAsync(p => p.AnuladoEn == null && ids.Contains(p.NovedadId)))
                return Volver(error: "Esos días tienen vacaciones cargadas: primero corregí o anulá la toma en Vacaciones.");
            var lista = string.Join("; ", superpuestas.Select(n => $"{EstadoDia.Capitalizar(n.Justificacion?.Descripcion ?? n.Descripcion)} {Rango(n.Desde, n.Hasta)}"));
            if (!lic.Reemplazar) return Volver(error: $"Se superpone con {lista}. Volvé a cargarla y confirmá: la anterior se corta en esos días.");
            foreach (var (desde, hasta) in rangos)
            {
                foreach (var n in await SuperpuestasAsync([(desde, hasta)])) await CortarAsync(n.Id, desde, hasta, motivo.Descripcion);
                await db.SaveChangesAsync();
            }
        }
        var empleado = await db.Empleados.FirstAsync(e => e.Id == Id);
        foreach (var (desde, hasta) in rangos)
        {
            var nueva = db.Novedades.Add(new Novedad
            {
                Tipo = TipoNovedad.Justificacion, Descripcion = motivo.Descripcion, Desde = desde, Hasta = hasta,
                DiasSemana = lic.SoloHabiles && lic.Fechas.Count == 0 ? "1111100" : "1111111", JustificacionId = motivo.Id,
                Observacion = string.IsNullOrWhiteSpace(lic.Observacion) ? null : lic.Observacion.Trim(),
                Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow, Empleados = [empleado],
            }).Entity;
            if (adjunto != null)
                db.NovedadAdjuntos.Add(new NovedadAdjunto
                {
                    Novedad = nueva, Nombre = adjunto.Nombre, TipoContenido = adjunto.TipoContenido, Contenido = adjunto.Contenido,
                    Tamano = adjunto.Tamano, SubidoPor = adjunto.SubidoPor, SubidoEn = adjunto.SubidoEn,
                });
        }
        await db.SaveChangesAsync();
        int dias = rangos.Sum(r => r.Hasta.DayNumber - r.Desde.DayNumber + 1);
        var cuando = string.Join(", ", rangos.Select(r => r.Desde == r.Hasta ? $"{r.Desde:dd/MM}" : $"del {r.Desde:dd/MM} al {r.Hasta:dd/MM}"));
        var texto = $"Listo: se cargó {EstadoDia.Capitalizar(motivo.Descripcion)} a {empleado.Apellido}, {empleado.Nombre}: {cuando} ({dias} {(dias == 1 ? "día" : "días")}).";
        if (motivo.PideComprobante && adjunto == null) texto += " Falta adjuntar el comprobante: se puede subir después desde \"Novedades del mes\".";
        return Volver(texto + (superpuestas.Count > 0 ? " La novedad anterior quedó cortada en esos días." : ""));
    }

    /// <summary>Sube el comprobante (certificado) de una novedad ya cargada, o agrega otro.</summary>
    public async Task<IActionResult> OnPostAdjuntarComprobanteAsync(int novedadId, IFormFile? comprobante)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        if (!await db.Novedades.AnyAsync(n => n.Id == novedadId && n.AnuladaEn == null && n.Empleados.Any(e => e.Id == Id)))
            return Volver(error: "La novedad no existe o fue anulada.");
        var (adjunto, error) = await Comprobantes.LeerAsync(comprobante, alcance.NombreUsuario);
        if (error != null || adjunto == null) return Volver(error: error ?? "Elegí el archivo del comprobante.");
        adjunto.NovedadId = novedadId;
        db.NovedadAdjuntos.Add(adjunto);
        await db.SaveChangesAsync();
        return Volver("Listo: se guardó el comprobante.");
    }

    /// <summary>Muestra un comprobante (solo a quien puede cargar novedades: es informacion medica).</summary>
    public async Task<IActionResult> OnGetComprobanteAsync(int adjuntoId)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        if (!await (await alcance.PermitidosAsync()).AnyAsync(e => e.Id == Id)) return NotFound();
        var a = await db.NovedadAdjuntos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == adjuntoId && x.Novedad!.Empleados.Any(e => e.Id == Id));
        if (a == null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(a.Contenido, a.TipoContenido, a.TipoContenido == "application/pdf" || a.TipoContenido.StartsWith("image/") ? null : a.Nombre);
    }

    /// <summary>Asigna un horario desde una fecha: cierra el anterior el dia previo. Cronos ya no lo cambia.</summary>
    public async Task<IActionResult> OnPostCambiarHorarioAsync(int horarioId, DateOnly desde, DateOnly? inicioRotacion, string? observacion)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var horario = await db.Horarios.FirstOrDefaultAsync(h => h.Id == horarioId && h.Activo);
        if (horario == null) return Volver(error: "Elegí un horario de la lista.");
        var actual = await db.EmpleadoHorarios.Where(x => x.EmpleadoId == Id)
            .OrderByDescending(x => x.VigenteDesde).FirstOrDefaultAsync();
        if (actual != null && desde < actual.VigenteDesde)
            return Volver(error: $"Ya tiene un horario que rige desde el {actual.VigenteDesde:dd/MM/yyyy}. Elegí esa fecha o una posterior.");
        if (actual != null && actual.HorarioId == horarioId && actual.VigenteHasta == null && inicioRotacion == actual.InicioRotacion)
            return Volver(error: $"Ya tiene el horario {horario.Descripcion}.");
        var nota = string.IsNullOrWhiteSpace(observacion) ? null : observacion.Trim();
        if (actual != null && desde == actual.VigenteDesde)
        {
            actual.HorarioId = horarioId; actual.VigenteHasta = null;
            actual.InicioRotacion = horario.Rotativo ? inicioRotacion : null;
            actual.Usuario = alcance.NombreUsuario; actual.CreadoEn = DateTime.UtcNow; actual.Observacion = nota;
        }
        else
        {
            if (actual != null && (actual.VigenteHasta == null || actual.VigenteHasta >= desde)) actual.VigenteHasta = desde.AddDays(-1);
            db.EmpleadoHorarios.Add(new EmpleadoHorario
            {
                EmpleadoId = Id, HorarioId = horarioId, VigenteDesde = desde,
                InicioRotacion = horario.Rotativo ? inicioRotacion : null,
                Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow, Observacion = nota,
            });
        }
        await db.SaveChangesAsync();
        return Volver($"Listo: desde el {desde:dd/MM/yyyy} tiene el horario {horario.Descripcion}.");
    }

    public async Task<IActionResult> OnPostDarDeBajaAsync(DateOnly fecha, string? motivo)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        if (string.IsNullOrWhiteSpace(motivo)) return Volver(error: "Para dar de baja hay que indicar el motivo.");
        if (fecha > DateOnly.FromDateTime(DateTime.Today)) return Volver(error: "La fecha de baja no puede ser posterior a hoy.");
        int n = await bajas.DarDeBajaAsync([Id], fecha, motivo.Trim());
        return n == 0 ? Volver(error: "La persona ya estaba dada de baja.")
            : Volver($"Listo: se dio de baja desde el {fecha:dd/MM/yyyy}. Ya no aparece en las listas ni como ausente después de esa fecha.");
    }

    /// <summary>
    /// Corrige los datos de la persona. Documento y CUIL se cargan aca (Cronos no los tiene y un vacio de Cronos no los borra);
    /// apellido, nombre y sector, solo si la persona no viene de Cronos (si viene, la sincronizacion los pisa: se corrigen en Cronos).
    /// </summary>
    /// <summary>Datos de legajo que se cargan solo en Asis (Cronos no los tiene).</summary>
    public class DatosLegajo
    {
        public DateOnly? FechaNacimiento { get; set; }
        public string? Sexo { get; set; }
        [StringLength(30)] public string? EstadoCivil { get; set; }
        [StringLength(40)] public string? Nacionalidad { get; set; }
        [StringLength(150)] public string? Domicilio { get; set; }
        [StringLength(80)] public string? Localidad { get; set; }
        [StringLength(60)] public string? Provincia { get; set; }
        [StringLength(10)] public string? CodigoPostal { get; set; }
        [StringLength(40)] public string? Telefono { get; set; }
        [StringLength(120)] public string? Mail { get; set; }
        [StringLength(100)] public string? ContactoEmergencia { get; set; }
        [StringLength(40)] public string? TelefonoEmergencia { get; set; }
        [StringLength(80)] public string? ObraSocial { get; set; }
        [StringLength(80)] public string? Puesto { get; set; }
        [StringLength(1000)] public string? NotasLegajo { get; set; }
    }

    public async Task<IActionResult> OnPostDatosAsync(string? apellido, string? nombre, string? documento, string? cuil, int? seccionId, int? asignacionId,
        bool calculaExtras, bool sabadoIngles, [FromForm] DatosLegajo legajo)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var e = await db.Empleados.FirstAsync(x => x.Id == Id);
        static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        e.Documento = Limpio(documento);
        var cuilLimpio = Limpio(cuil);
        if (cuilLimpio != null)
        {
            var digitos = new string(cuilLimpio.Where(char.IsDigit).ToArray());
            if (digitos.Length != 11) return Volver(error: "El CUIL tiene que tener 11 números (por ejemplo 20-12345678-9).");
            if (!CuilValido(digitos)) return Volver(error: "El CUIL no es válido: revisá el último número (dígito verificador).");
            cuilLimpio = $"{digitos[..2]}-{digitos[2..10]}-{digitos[10]}";
        }
        e.Cuil = cuilLimpio;
        if (!ModelState.IsValid) return Volver(error: "Algún dato de la ficha es demasiado largo.");
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        if (legajo.FechaNacimiento is DateOnly fn && (fn > hoy.AddYears(-14) || fn < hoy.AddYears(-100)))
            return Volver(error: "Revisá la fecha de nacimiento.");
        var mail = Limpio(legajo.Mail);
        if (mail != null && !new EmailAddressAttribute().IsValid(mail)) return Volver(error: "El mail no es válido.");
        if (asignacionId != e.AsignacionId && ((asignacionId != null && !await db.Asignaciones.AnyAsync(a => a.Id == asignacionId && a.Activa)) || !await alcance.PuedeAsignarAAsync(asignacionId)))
            return Volver(error: "Elegí una asignación válida.");
        if (asignacionId != e.AsignacionId) await traslados.CorregirAsync([e.Id], asignacionId); // correccion: un traslado se hace con "Trasladar"
        e.AsignacionId = asignacionId;
        e.FechaNacimiento = legajo.FechaNacimiento;
        e.Sexo = legajo.Sexo is "F" or "M" or "X" ? legajo.Sexo : null;
        e.EstadoCivil = Limpio(legajo.EstadoCivil);
        e.Nacionalidad = Limpio(legajo.Nacionalidad);
        e.Domicilio = Limpio(legajo.Domicilio);
        e.Localidad = Limpio(legajo.Localidad);
        e.Provincia = Limpio(legajo.Provincia);
        e.CodigoPostal = Limpio(legajo.CodigoPostal);
        e.Telefono = Limpio(legajo.Telefono);
        e.Mail = mail?.ToLowerInvariant();
        e.ContactoEmergencia = Limpio(legajo.ContactoEmergencia);
        e.TelefonoEmergencia = Limpio(legajo.TelefonoEmergencia);
        e.ObraSocial = Limpio(legajo.ObraSocial);
        e.Puesto = Limpio(legajo.Puesto);
        e.NotasLegajo = Limpio(legajo.NotasLegajo);
        if (string.IsNullOrWhiteSpace(apellido)) return Volver(error: "El apellido no puede quedar vacío.");
        e.Apellido = apellido.Trim().ToUpperInvariant();
        e.Nombre = Limpio(nombre)?.ToUpperInvariant();
        // El sector se cambia en Asis para todos; si la persona viene de Cronos, desde ahora Cronos ya no lo cambia.
        if (seccionId != e.SeccionId)
        {
            if (seccionId != null && !await db.Secciones.AnyAsync(s => s.Id == seccionId && !s.EsBaja)) return Volver(error: "Elegí un sector válido.");
            await traslados.CorregirSectorAsync(e.Id, seccionId); // correccion: un cambio de sector se hace con "Cambiar de sector"
            e.SeccionId = seccionId;
            if (e.CronosIdPersona != null) e.SectorDesdeAsis = true;
        }
        // Extras y sabado ingles: cambian el calculo de horas. Si la persona viene de Cronos, desde ahora Cronos ya no los cambia.
        if (calculaExtras != e.CalculaExtras || sabadoIngles != e.SabadoIngles)
        {
            e.CalculaExtras = calculaExtras;
            e.SabadoIngles = sabadoIngles;
            if (e.CronosIdPersona != null) e.CondicionesDesdeAsis = true;
        }
        e.ActualizadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Volver("Listo: se guardaron los datos del legajo.");
    }

    /// <summary>Traslado a otra asignacion (Central, Sucursales...) desde una fecha, con su sector y horario nuevos.</summary>
    public async Task<IActionResult> OnPostTrasladarAsync(int asignacionId, DateOnly desde, int? seccionId, int? horarioId, string? observacion)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        if (!await alcance.PuedeAsignarAAsync(asignacionId)) return Volver(error: "No tenés permiso para trasladar a esa asignación.");
        var error = await traslados.TrasladarAsync(Id, new Traslados.Pedido(asignacionId, desde, seccionId, horarioId, observacion));
        if (error != null) return Volver(error: error);
        var destino = await db.Asignaciones.Where(a => a.Id == asignacionId).Select(a => a.Nombre).FirstAsync();
        return Volver($"Listo: desde el {desde:dd/MM/yyyy} está en {destino}. Sus fichadas anteriores siguen siendo suyas. Si va a fichar en otros relojes, falta enrolarlo ahí (Más → Relojes y enrolamiento).");
    }

    /// <summary>Pase a otro sector desde una fecha, con historial (y, si se pide, al horario habitual del sector).</summary>
    public async Task<IActionResult> OnPostCambiarSectorAsync(int seccionId, DateOnly desde, bool cambiarHorario, string? observacion)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var error = await traslados.CambiarSectorAsync(Id, seccionId, desde, cambiarHorario, observacion);
        if (error != null) return Volver(error: error);
        var sector = await db.Secciones.Where(s => s.Id == seccionId).Select(s => s.Descripcion).FirstAsync();
        return Volver($"Listo: desde el {desde:dd/MM/yyyy} está en {sector}" + (cambiarHorario ? ", con su horario." : ". El horario sigue igual."));
    }

    /// <summary>Foto del empleado. La version va en la direccion, asi que se puede guardar en cache.</summary>
    public async Task<IActionResult> OnGetFotoAsync()
    {
        if (!await alcance.PuedeVerAsync(Id)) return Forbid();
        var f = await db.EmpleadoFotos.AsNoTracking().FirstOrDefaultAsync(x => x.EmpleadoId == Id);
        if (f == null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=2592000";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(f.Contenido, f.Tipo);
    }

    public async Task<IActionResult> OnPostFotoAsync(IFormFile? foto)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var (contenido, tipo, error) = await Fotos.LeerAsync(foto);
        if (error != null) return Volver(error: error);
        var actual = await db.EmpleadoFotos.FindAsync(Id);
        if (actual == null) db.EmpleadoFotos.Add(new EmpleadoFoto { EmpleadoId = Id, Contenido = contenido!, Tipo = tipo! });
        else { actual.Contenido = contenido!; actual.Tipo = tipo!; }
        var e = await db.Empleados.FirstAsync(x => x.Id == Id);
        e.FotoActualizada = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Volver("Listo: se guardó la foto.");
    }

    public async Task<IActionResult> OnPostQuitarFotoAsync()
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        if (await db.EmpleadoFotos.FindAsync(Id) is { } f) db.EmpleadoFotos.Remove(f);
        var e = await db.Empleados.FirstAsync(x => x.Id == Id);
        e.FotoActualizada = null;
        await db.SaveChangesAsync();
        return Volver("Listo: se quitó la foto.");
    }

    /// <summary>Digito verificador del CUIL/CUIT (modulo 11).</summary>
    public static bool CuilValido(string d)
    {
        int[] pesos = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        int suma = pesos.Select((p, i) => p * (d[i] - '0')).Sum();
        int resto = 11 - suma % 11;
        int verificador = resto == 11 ? 0 : resto == 10 ? 9 : resto;
        return verificador == d[10] - '0';
    }

    /// <summary>Marca que la persona no usa reloj (o que vuelve a fichar).</summary>
    public async Task<IActionResult> OnPostNoFichaAsync(bool noFicha)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var e = await db.Empleados.FirstAsync(x => x.Id == Id);
        e.NoFicha = noFicha;
        // Los cargados sin reloj tienen numero negativo: al volver a fichar se enrola con el legajo.
        bool numeroNuevo = false;
        if (!noFicha && e.NumeroReloj < 0 && int.TryParse(e.Legajo, out var leg) && !await db.Empleados.AnyAsync(x => x.NumeroReloj == leg))
        {
            e.NumeroReloj = leg; numeroNuevo = true;
        }
        e.ActualizadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Volver(noFicha ? "Listo: no ficha. Ya no figura como ausente ni en los controles de asistencia."
            : $"Listo: vuelve a fichar con el número {e.NumeroReloj}." + (numeroNuevo ? " Falta enrolarlo en el reloj (\"Relojes y enrolamiento\")." : ""));
    }

    /// <summary>
    /// Lactancia: reduce la jornada (una hora cada 8, proporcional) entre dos fechas. Convive con las novedades del periodo.
    /// Puede empezar antes de hoy (se carga tarde): el calculo de esos dias cambia, como con cualquier novedad.
    /// </summary>
    public async Task<IActionResult> OnPostLactanciaAsync(DateOnly desde, DateOnly hasta, string? observacion)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var cfg = await configuracionSistema.ObtenerAsync();
        if (hasta < desde) return Volver(error: "La fecha \"hasta\" no puede ser anterior a \"desde\".");
        if (hasta > desde.AddYears(3)) return Volver(error: "La lactancia puede durar hasta 3 años.");
        if (await db.EmpleadoReducciones.AnyAsync(r => r.EmpleadoId == Id && r.AnuladaEn == null && r.Desde <= hasta && r.Hasta >= desde))
            return Volver(error: "Ya tiene una lactancia cargada en esas fechas: anulala primero para cargar otra.");
        observacion = observacion?.Trim();
        db.EmpleadoReducciones.Add(new EmpleadoReduccion
        {
            EmpleadoId = Id, Motivo = MotivosReduccion.Lactancia, Desde = desde, Hasta = hasta, MinutosPorJornada = cfg.LactanciaMinutosPorJornada,
            Observacion = string.IsNullOrEmpty(observacion) ? null : observacion.Length > 300 ? observacion[..300] : observacion,
            CreadoPor = alcance.NombreUsuario, CreadoEn = DateTime.Now,
        });
        await db.SaveChangesAsync();
        return Volver($"Listo: lactancia del {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy}. Cada día debe {cfg.LactanciaMinutosPorJornada} min menos por cada 8 horas de jornada; lo que trabaje de más es extra.");
    }

    public async Task<IActionResult> OnPostAnularLactanciaAsync(int reduccionId)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var r = await db.EmpleadoReducciones.FirstOrDefaultAsync(x => x.Id == reduccionId && x.EmpleadoId == Id && x.AnuladaEn == null);
        if (r == null) return Volver(error: "No se encontró la lactancia.");
        r.AnuladaEn = DateTime.Now;
        r.AnuladaPor = alcance.NombreUsuario;
        await db.SaveChangesAsync();
        return Volver($"Listo: se anuló la lactancia del {r.Desde:dd/MM/yyyy} al {r.Hasta:dd/MM/yyyy}; esos días vuelven a su jornada completa.");
    }

    /// <summary>Bloquea a la persona en todos los relojes (sancion u otro motivo), entre dos fechas o hasta levantarlo.</summary>
    public async Task<IActionResult> OnPostBloquearAsync(DateOnly desde, DateOnly? hasta, string? motivo)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        motivo = motivo?.Trim();
        if (string.IsNullOrEmpty(motivo)) return Volver(error: "Escribí el motivo del bloqueo.");
        if (desde < hoy || desde > hoy.AddDays(90)) return Volver(error: "El bloqueo tiene que empezar hoy o dentro de los próximos 90 días.");
        if (hasta < desde) return Volver(error: "La fecha \"hasta\" no puede ser anterior a \"desde\".");
        if (hasta > desde.AddYears(1)) return Volver(error: "El bloqueo puede durar hasta un año. Para más, dejá \"hasta\" vacío y levantalo cuando corresponda.");
        var ya = (await db.EmpleadoBloqueos.Where(b => b.EmpleadoId == Id && b.LevantadoEn == null).ToListAsync()).Any(b => b.Pendiente(hoy));
        if (ya) return Volver(error: "Ya tiene un bloqueo cargado: levantalo primero para cargar otro.");
        db.EmpleadoBloqueos.Add(new EmpleadoBloqueo
        {
            EmpleadoId = Id, Desde = desde, Hasta = hasta, Motivo = motivo.Length > 200 ? motivo[..200] : motivo,
            CreadoPor = alcance.NombreUsuario, CreadoEn = DateTime.Now,
        });
        await db.SaveChangesAsync();
        await PlanBloqueos.RevisarYaAsync(db);
        var numero = await db.Empleados.Where(e => e.Id == Id).Select(e => e.NumeroReloj).FirstAsync();
        var enrolada = await db.RelojEnrolados.AnyAsync(x => x.NumeroReloj == numero);
        var cuando = desde == hoy ? "En el próximo minuto se le inhabilitan" : $"El {desde:dd/MM} se le inhabilitan";
        return Volver($"Listo: {cuando} la cara, la huella y la tarjeta en los relojes" + (hasta is DateOnly h ? $", hasta el {h:dd/MM/yyyy} inclusive." : ", hasta que levantes el bloqueo.")
            + (enrolada ? "" : " Ojo: según la última lectura de los relojes no está enrolada en ninguno."));
    }

    /// <summary>
    /// Entrega, cambio o baja de la tarjeta: queda en Asis y el conector la graba en los relojes elegidos (si la persona no
    /// esta en un reloj, la crea con la tarjeta). Una tarjeta de alguien dado de baja se le quita a esa persona primero.
    /// </summary>
    public async Task<IActionResult> OnPostTarjetaAsync(string? numero, List<int> relojes, bool quitar)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        uint n = 0;
        if (!quitar)
        {
            if (Tarjetas.Numero(numero) is not uint t)
                return Volver(error: "No es un número de tarjeta válido. Copiá el número impreso en la tarjeta: el largo (0002460100) o el corto (037,35268).");
            n = t;
        }
        var e = await db.Empleados.FirstAsync(x => x.Id == Id);
        if (e.NumeroReloj <= 0) return Volver(error: "No tiene número de reloj: no ficha. Marcá primero que vuelve a fichar (Más → Vuelve a fichar).");
        var destinos = await db.Relojes.Where(r => relojes.Contains(r.Id) && r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n)
            .Select(r => r.Id).ToListAsync();
        if (destinos.Count == 0) return Volver(error: "Marcá al menos un reloj.");
        var ahora = DateTime.Now;
        var bytes = PlantillaTexto.ABytes([unchecked((int)n)]);
        string aviso = "";
        if (n != 0)
        {
            var otros = await db.PlantillasBiometricas.Include(p => p.Empleado)
                .Where(p => p.Tipo == TipoPlantilla.Tarjeta && p.EmpleadoId != Id && p.Datos == bytes).ToListAsync();
            if (otros.FirstOrDefault(p => p.Empleado!.Activo) is { } activo)
                return Volver(error: $"Esa tarjeta es de {activo.Empleado!.Apellido}, {activo.Empleado.Nombre}, que está activa. Quitásela primero desde su ficha.");
            // Tarjeta devuelta por alguien dado de baja: se le quita en los relojes donde la tenga, antes de grabarla aca.
            foreach (var o in otros)
            {
                var donde = await db.RelojEnrolados.Where(x => x.NumeroReloj == o.Empleado!.NumeroReloj && x.Respaldos.Contains("11")).Select(x => x.RelojId).ToListAsync();
                foreach (var r in donde)
                    db.RelojTarjetas.Add(new RelojTarjeta { RelojId = r, EmpleadoId = o.EmpleadoId, NumeroReloj = o.Empleado!.NumeroReloj, Tarjeta = 0, PedidoEn = ahora, PedidoPor = alcance.NombreUsuario });
                o.Datos = []; o.Origen = TipoPlantilla.OrigenAsis; o.ActualizadoEn = DateTime.UtcNow;
                aviso += $" La tarjeta era de {o.Empleado!.Apellido}, {o.Empleado.Nombre} (dada de baja): se le quita.";
            }
        }
        await db.RelojTarjetas.Where(x => x.EmpleadoId == Id && destinos.Contains(x.RelojId) && x.GrabadaEn == null && !x.Cancelado)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Cancelado, true));
        foreach (var r in destinos)
            db.RelojTarjetas.Add(new RelojTarjeta { RelojId = r, EmpleadoId = Id, NumeroReloj = e.NumeroReloj, Tarjeta = n, PedidoEn = ahora.AddMilliseconds(1), PedidoPor = alcance.NombreUsuario });
        var plantilla = await db.PlantillasBiometricas.FirstOrDefaultAsync(p => p.EmpleadoId == Id && p.Tipo == TipoPlantilla.Tarjeta && p.Indice == 0);
        if (plantilla == null)
        {
            plantilla = new PlantillaBiometrica { EmpleadoId = Id, Tipo = TipoPlantilla.Tarjeta, Indice = 0, Datos = [], Origen = TipoPlantilla.OrigenAsis, CreadoEn = DateTime.UtcNow };
            db.PlantillasBiometricas.Add(plantilla);
        }
        plantilla.Datos = n == 0 ? [] : bytes;
        plantilla.Origen = TipoPlantilla.OrigenAsis;
        plantilla.ActualizadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Volver((n == 0 ? "Listo: en el próximo minuto se le quita la tarjeta" : $"Listo: en el próximo minuto se graba la tarjeta {Tarjetas.Texto(n)}")
            + $" en {destinos.Count} {(destinos.Count == 1 ? "reloj" : "relojes")}. La anterior deja de funcionar." + aviso + " El estado de cada reloj se ve en la ficha.");
    }

    public async Task<IActionResult> OnPostDesbloquearAsync()
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var abiertos = (await db.EmpleadoBloqueos.Where(b => b.EmpleadoId == Id && b.LevantadoEn == null).ToListAsync()).Where(b => b.Pendiente(hoy)).ToList();
        foreach (var b in abiertos) { b.LevantadoEn = DateTime.Now; b.LevantadoPor = alcance.NombreUsuario; }
        await db.SaveChangesAsync();
        await PlanBloqueos.RevisarYaAsync(db);
        var suspendida = await db.Sanciones.AnyAsync(s => s.EmpleadoId == Id && s.AnuladaEn == null && s.Dias > 0 && s.Desde <= hoy && s.Hasta >= hoy);
        return Volver(suspendida
            ? "Listo: se levantó el bloqueo, pero sigue bloqueada porque está suspendida (sanción). Se habilita sola al terminar la suspensión, o anulando la sanción."
            : "Listo: se levantó el bloqueo. En el próximo minuto se le vuelven a habilitar sus credenciales en los relojes.");
    }

    public async Task<IActionResult> OnPostReactivarAsync()
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        await bajas.ReactivarAsync(Id);
        await PlanBloqueos.RevisarYaAsync(db);
        return Volver("Listo: la persona vuelve a estar activa.");
    }

    /// <summary>Deshace el ultimo cambio de horario hecho desde el panel: vuelve el horario anterior.</summary>
    public async Task<IActionResult> OnPostDeshacerHorarioAsync(int asignacionId)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var ultima = await db.EmpleadoHorarios.Where(x => x.EmpleadoId == Id).OrderByDescending(x => x.VigenteDesde).FirstOrDefaultAsync();
        if (ultima == null || ultima.Id != asignacionId || ultima.Usuario == null)
            return Volver(error: "Solo se puede deshacer el último cambio de horario hecho desde el panel.");
        var anterior = await db.EmpleadoHorarios.Where(x => x.EmpleadoId == Id && x.VigenteDesde < ultima.VigenteDesde)
            .OrderByDescending(x => x.VigenteDesde).FirstOrDefaultAsync();
        if (anterior == null) return Volver(error: "Es el único horario que tiene: elegí otro con \"Cambiar horario\".");
        anterior.VigenteHasta = null;
        db.EmpleadoHorarios.Remove(ultima);
        await db.SaveChangesAsync();
        return Volver("Listo: se deshizo el cambio de horario.");
    }

    public async Task<IActionResult> OnPostAnularLicenciaAsync(int novedadId)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        var n = await NovedadDeEsteEmpleadoAsync(novedadId);
        if (n == null) return Volver(error: "La novedad no existe o ya fue anulada.");
        n.AnuladaEn = DateTime.UtcNow;
        n.AnuladaPor = alcance.NombreUsuario;
        await db.SaveChangesAsync();
        return Volver("Listo: se anuló la novedad. Esos días vuelven a pedir fichadas.");
    }

    /// <summary>Corrige motivo y fechas de una novedad (por ejemplo, cargada en el dia equivocado).</summary>
    public async Task<IActionResult> OnPostEditarLicenciaAsync(int novedadId, int? justificacionId, DateOnly desde, DateOnly hasta, string? observacion)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        if (hasta < desde) return Volver(error: "La fecha 'hasta' no puede ser anterior a 'desde'.");
        if (hasta.DayNumber - desde.DayNumber > 365) return Volver(error: "Una novedad no puede durar más de un año.");
        var motivo = justificacionId == null ? null : await db.Justificaciones.FindAsync(justificacionId);
        if (motivo == null) return Volver(error: "Elegí el motivo.");
        var n = await NovedadDeEsteEmpleadoAsync(novedadId);
        if (n == null) return Volver(error: "La novedad no existe o ya fue anulada.");
        var antes = $"{EstadoDia.Capitalizar(n.Justificacion?.Descripcion ?? n.Descripcion)} {Rango(n.Desde, n.Hasta)}";
        n.JustificacionId = motivo.Id;
        n.Descripcion = motivo.Descripcion;
        n.Desde = desde; n.Hasta = hasta;
        n.Observacion = string.IsNullOrWhiteSpace(observacion) ? null : observacion.Trim();
        var nota = $"Corregida por {alcance.NombreUsuario} el {DateTime.Now:dd/MM/yyyy}; antes: {antes}.";
        n.Observacion = n.Observacion == null ? nota : $"{n.Observacion} ({nota})";
        if (n.Observacion.Length > 200) n.Observacion = n.Observacion[..200];
        await db.SaveChangesAsync();
        return Volver($"Listo: la novedad quedó {Rango(desde, hasta)}.");
    }

    private static string Rango(DateOnly d, DateOnly h) => d == h ? $"el {d:dd/MM}" : $"del {d:dd/MM} al {h:dd/MM}";

    /// <summary>
    /// La novedad de este empleado lista para cambiarla, sin afectar a nadie mas: si vino de Cronos deja de
    /// sincronizarse; si ademas abarca a otras personas, se separa una copia solo para este empleado.
    /// </summary>
    private async Task<Novedad?> NovedadDeEsteEmpleadoAsync(int novedadId)
    {
        var n = await db.Novedades.Include(x => x.Empleados).Include(x => x.Justificacion)
            .FirstOrDefaultAsync(x => x.Id == novedadId && x.AnuladaEn == null && x.Empleados.Any(e => e.Id == Id));
        if (n == null) return null;
        n.SincronizaCronos = false;
        if (n.Empleados.Count == 1) return n;
        var empleado = n.Empleados.First(e => e.Id == Id);
        n.Empleados.Remove(empleado);
        var copia = new Novedad
        {
            Tipo = n.Tipo, Descripcion = n.Descripcion, Desde = n.Desde, Hasta = n.Hasta, DiasSemana = n.DiasSemana,
            HorarioId = n.HorarioId, JustificacionId = n.JustificacionId, Justificacion = n.Justificacion, Observacion = n.Observacion,
            Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow, SincronizaCronos = false, Empleados = [empleado],
        };
        db.Novedades.Add(copia);
        return copia;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await CargarAsync()) return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostAgregarFichadaAsync([FromForm] AltaFichada alta)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        if (alta.Fecha > DateOnly.FromDateTime(DateTime.Today)) return Volver(error: "No se puede agregar una fichada en un día que todavía no pasó.");
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(alta.Motivo))
            return Volver(error: "Para agregar una fichada hay que completar el día, la hora y el motivo.");
        db.FichadasAjustes.Add(new FichadaAjuste
        {
            EmpleadoId = Id, Tipo = TipoAjuste.Alta, FechaHora = alta.Fecha.ToDateTime(alta.Hora),
            Motivo = alta.Motivo.Trim(), Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return Volver($"Listo: se agregó la fichada del {alta.Fecha:dd/MM} a las {alta.Hora:HH\\:mm}.");
    }

    public async Task<IActionResult> OnPostAnularFichadaAsync(string origen, long origenId, string motivo)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        if (string.IsNullOrWhiteSpace(motivo)) return Volver(error: "El motivo es obligatorio.");
        if (origen is not (OrigenFichada.Reloj or OrigenFichada.Cronos or OrigenFichada.Ajuste)) return BadRequest();
        // Solo se puede anular una fichada que hoy vale para este empleado.
        bool existe = await db.FichadasEfectivas.AnyAsync(f => f.EmpleadoId == Id && f.Origen == origen && f.OrigenId == origenId);
        if (!existe) return Volver(error: "La fichada ya no esta vigente.");
        db.FichadasAjustes.Add(new FichadaAjuste
        {
            EmpleadoId = Id, Tipo = TipoAjuste.Baja, Origen = origen, OrigenId = origenId,
            Motivo = motivo.Trim(), Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return Volver("Listo: la fichada se dejó de contar. La original queda guardada en el historial.");
    }

    public async Task<IActionResult> OnPostDeshacerAjusteAsync(long ajusteId, string motivo)
    {
        if (!await CargarPermisosAsync() || !PuedeCorregir) return Forbid();
        var a = await db.FichadasAjustes.FirstOrDefaultAsync(x => x.Id == ajusteId && x.EmpleadoId == Id && x.AnuladoEn == null);
        if (a == null) return Volver(error: "El ajuste no existe o ya fue deshecho.");
        a.AnuladoEn = DateTime.UtcNow;
        a.AnuladoPor = alcance.NombreUsuario;
        a.AnuladoMotivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        await db.SaveChangesAsync();
        return Volver("Listo: la corrección se deshizo.");
    }

    public async Task<IActionResult> OnPostAgregarNovedadAsync([FromForm] NuevaNovedad nov)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        if (!ModelState.IsValid || nov.JustificacionId == null) return Volver(error: "Para justificar una salida hay que completar el día, las horas y el motivo.");
        var desde = nov.Fecha.ToDateTime(nov.Desde);
        var hasta = nov.Fecha.ToDateTime(nov.Hasta);
        if (hasta <= desde) hasta = hasta.AddDays(1); // novedad que cruza la medianoche
        // Motivo con tope (consulta familiar: 4 h): cubre hasta ahi desde que salio; el resto queda para justificar aparte.
        string tope = "";
        if (await db.Justificaciones.Where(j => j.Id == nov.JustificacionId).Select(j => j.HorasQueCubre).FirstOrDefaultAsync() is int horas
            && hasta > desde.AddHours(horas))
        {
            tope = $" El motivo cubre hasta {horas} {(horas == 1 ? "hora" : "horas")}: lo que sigue (de {desde.AddHours(horas):HH:mm} a {hasta:HH:mm}) queda sin justificar.";
            hasta = desde.AddHours(horas);
        }
        db.NovedadesHorarias.Add(new NovedadHoraria
        {
            EmpleadoId = Id, Desde = desde, Hasta = hasta, JustificacionId = nov.JustificacionId.Value,
            Observacion = string.IsNullOrWhiteSpace(nov.Observacion) ? null : nov.Observacion.Trim(),
            Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return Volver($"Listo: se justificó la salida del {desde:dd/MM}, de {desde:HH:mm} a {hasta:HH:mm}." + tope);
    }

    public async Task<IActionResult> OnPostAnularNovedadAsync(long novedadId)
    {
        if (!await CargarPermisosAsync() || !PuedeNovedades) return Forbid();
        var n = await db.NovedadesHorarias.FirstOrDefaultAsync(x => x.Id == novedadId && x.EmpleadoId == Id && x.AnuladaEn == null);
        if (n == null) return Volver(error: "La novedad no existe o ya fue anulada.");
        n.AnuladaEn = DateTime.UtcNow;
        n.AnuladaPor = alcance.NombreUsuario;
        await db.SaveChangesAsync();
        return Volver("Listo: se quitó la justificación.");
    }

    private IActionResult Volver(string? mensaje = null, string? error = null)
    {
        if (mensaje != null) TempData["Mensaje"] = mensaje;
        if (error != null) TempData["Error"] = error;
        if (!string.IsNullOrEmpty(VolverA) && Url.IsLocalUrl(VolverA)) return LocalRedirect(VolverA);
        return RedirectToPage(new { Id, Mes });
    }

    private async Task<bool> CargarPermisosAsync()
    {
        if (!await alcance.PuedeVerAsync(Id)) return false;
        PuedeCorregir = (await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded;
        PuedeNovedades = (await autorizacion.AuthorizeAsync(User, Politicas.CargarNovedades)).Succeeded;
        return true;
    }

    private async Task<bool> CargarAsync()
    {
        if (!await CargarPermisosAsync()) return false;
        Empleado = await db.Empleados.AsNoTracking().Include(e => e.Seccion).Include(e => e.Asignacion).FirstAsync(e => e.Id == Id);
        Metodos = (await db.PlantillasBiometricas.Where(p => p.EmpleadoId == Id && p.Datos.Length > 0).Select(p => p.Tipo).Distinct().ToListAsync()).ToHashSet();
        var primero = DateTime.TryParseExact(Mes, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? DateOnly.FromDateTime(m) : new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        Mes = primero.ToString("yyyy-MM");
        Desde = primero;
        Hasta = primero.AddMonths(1).AddDays(-1);
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        // Los meses que vienen se ven completos (vacaciones y licencias cargadas para adelante), hasta un año y medio.
        if (Desde > hoy.AddMonths(18)) { Desde = new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(18); Hasta = Desde.AddMonths(1).AddDays(-1); Mes = Desde.ToString("yyyy-MM"); }

        var liquidados = await liquidacion.CalcularAsync([Empleado], Desde, Hasta);
        Dias = liquidados.Select(d => d.Fila).ToList();
        Horas = liquidados.Where(d => d.Horas != null).ToDictionary(d => d.Fila.Fecha, d => d.Horas!);
        Saldos = liquidados.Where(d => d.Saldo != null).ToDictionary(d => d.Fila.Fecha, d => d.Saldo!);
        SaldoDesde = liquidacion.SaldoDesde;
        ConceptosDelMes = liquidacion.ConceptosUsados(liquidados);
        var inicio = Desde.ToDateTime(TimeOnly.MinValue);
        var fin = Hasta.AddDays(2).ToDateTime(TimeOnly.MinValue);
        Ajustes = await db.FichadasAjustes.AsNoTracking().Where(a => a.EmpleadoId == Id)
            .OrderByDescending(a => a.CreadoEn).Take(50).ToListAsync();
        NovedadesHorarias = await db.NovedadesHorarias.AsNoTracking().Include(n => n.Justificacion)
            .Where(n => n.EmpleadoId == Id && n.Desde < fin && n.Hasta > inicio)
            .OrderBy(n => n.Desde).ToListAsync();
        Justificaciones = await db.Justificaciones.AsNoTracking().OrderBy(j => j.Descripcion).ToListAsync();
        HistorialHorarios = await db.EmpleadoHorarios.AsNoTracking().Include(x => x.Horario)
            .Where(x => x.EmpleadoId == Id).OrderByDescending(x => x.VigenteDesde).ToListAsync();
        Horarios = await alcance.HorariosAsync(Empleado.AsignacionId, usarFiltro: false); // los de su asignacion (Central o Sucursales)
        Secciones = await db.Secciones.AsNoTracking().Where(s => !s.EsBaja).OrderBy(s => s.Descripcion).ToListAsync();
        // Las permitidas (RRHH con asignaciones marcadas ve solo las suyas) y la que ya tiene.
        var permitidas = (await alcance.AsignacionesPermitidasAsync()).Select(a => a.Id).ToList();
        Asignaciones = await db.Asignaciones.AsNoTracking().Where(a => permitidas.Contains(a.Id) || a.Id == Empleado.AsignacionId).OrderBy(a => a.Nombre).ToListAsync();
        HistorialSectores = await db.EmpleadoSectores.AsNoTracking().Include(x => x.Seccion)
            .Where(x => x.EmpleadoId == Id).OrderByDescending(x => x.Desde).ToListAsync();
        HistorialAsignaciones = await db.EmpleadoAsignaciones.AsNoTracking().Include(x => x.Asignacion)
            .Where(x => x.EmpleadoId == Id).OrderByDescending(x => x.Desde).ToListAsync();
        if (PuedeCorregir) HorariosTraslado = await db.Horarios.AsNoTracking().Where(h => h.Activo).OrderBy(h => h.Descripcion).ToListAsync();
        Licencias = await db.Novedades.AsNoTracking().Include(n => n.Justificacion).Include(n => n.Empleados)
            .Where(n => n.Tipo == TipoNovedad.Justificacion && n.Desde <= Hasta && n.Hasta >= Desde && n.Empleados.Any(e => e.Id == Id))
            .OrderBy(n => n.Desde).ToListAsync();
        var idsLicencias = Licencias.Select(n => n.Id).ToList();
        ComprobantesPorNovedad = (await db.NovedadAdjuntos.AsNoTracking().Where(a => idsLicencias.Contains(a.NovedadId))
                .OrderBy(a => a.Id).Select(a => new { a.NovedadId, a.Id, a.Nombre }).ToListAsync())
            .GroupBy(a => a.NovedadId).ToDictionary(g => g.Key, g => g.Select(a => (a.Id, a.Nombre)).ToList());
        var claves = idsLicencias.Select(i => i.ToString()).ToList();
        var correcciones = (await db.Auditoria.AsNoTracking()
                .Where(a => a.Tabla == "novedades" && a.Accion == AccionesAuditoria.Modificacion && claves.Contains(a.RegistroId!))
                .OrderBy(a => a.Fecha).Select(a => new { a.RegistroId, a.Fecha, a.Usuario, a.Cambios }).ToListAsync())
            .Where(a => a.Cambios == null || !a.Cambios.Contains("\"AnuladaEn\"")) // la anulacion ya figura en la novedad
            .ToLookup(a => int.Parse(a.RegistroId!));
        var idsCronos = Licencias.Where(n => n.CronosId != null).Select(n => n.CronosId!.Value).ToList();
        var enCronos = (await db.NovedadesCronosHistorial.AsNoTracking().Where(h => idsCronos.Contains(h.CronosNovedadId))
            .OrderBy(h => h.Id).ToListAsync()).ToLookup(h => h.CronosNovedadId);
        static string Cuando(DateTime d) => $"el {d.ToLocalTime():dd/MM/yyyy} a las {d.ToLocalTime():HH:mm}";
        static string CuandoCronos(DateTime d) => $"el {d:dd/MM/yyyy} a las {d:HH:mm}"; // Cronos ya la da en hora local
        HistorialPorNovedad = Licencias.ToDictionary(n => n.Id, n =>
        {
            var lineas = new List<string>();
            if (n.CronosId is int cid)
            {
                var cronos = enCronos[cid].ToList();
                if (!cronos.Any(h => h.Accion == "Alta")) lineas.Add("Cargada en Cronos");
                lineas.AddRange(cronos.Select(h => $"{(h.Accion == "Alta" ? "Cargada" : "Corregida")} en Cronos por {h.Usuario} {CuandoCronos(h.Fecha)}"));
            }
            else lineas.Add(n.CreadoEn is DateTime c ? $"Cargada por {n.Usuario} {Cuando(c)}" : $"Cargada por {n.Usuario}");
            lineas.AddRange(correcciones[n.Id].Select(a => $"Corregida por {a.Usuario} {Cuando(a.Fecha)}"));
            if (n.AnuladaEn is DateTime an) lineas.Add($"Anulada por {n.AnuladaPor} {Cuando(an)}");
            return lineas;
        });
        var disponibles = await vacaciones.DisponiblesAsync(Id);
        VacacionesDisponibles = disponibles.Count > 0 ? disponibles.Values.Where(d => d > 0).Sum() : null;
        var historialContratos = await contratos.HistorialAsync(Id);
        if (historialContratos.FirstOrDefault() is Contrato vigente)
            ContratoVigente = Servicios.Contratos.Fila(Empleado, vigente, await contratos.ReglasAsync(), hoy, historialContratos.Any(c => c.Decision == DecisionContrato.Continua));
        if (PuedeCorregir)
        {
            var vigentes = db.Sanciones.AsNoTracking().Where(s => s.EmpleadoId == Id && s.AnuladaEn == null);
            SancionesUltimoAnio = await vigentes.Where(s => s.Fecha >= hoy.AddYears(-1)).GroupBy(s => s.Tipo).ToDictionaryAsync(g => g.Key, g => g.Count());
            SancionesSinFirma = await vigentes.CountAsync(s => !db.SancionDocumentos.Any(d => d.SancionId == s.Id));
        }
        Relojes = await db.EmpleadoRelojes.AsNoTracking().Include(r => r.Reloj).Where(r => r.EmpleadoId == Id).OrderBy(r => r.Reloj!.Nombre).ToListAsync();
        Bloqueo = (await db.EmpleadoBloqueos.AsNoTracking().Where(b => b.EmpleadoId == Id && b.LevantadoEn == null).OrderBy(b => b.Desde).ToListAsync())
            .FirstOrDefault(b => b.Pendiente(hoy));
        Lactancia = await db.EmpleadoReducciones.AsNoTracking().Where(r => r.EmpleadoId == Id && r.AnuladaEn == null && r.Hasta >= hoy)
            .OrderBy(r => r.Desde).FirstOrDefaultAsync();
        var cfgLactancia = await configuracionSistema.ObtenerAsync();
        LactanciaMeses = cfgLactancia.LactanciaMeses;
        LactanciaMinutos = cfgLactancia.LactanciaMinutosPorJornada;
        Suspension = await db.Sanciones.AsNoTracking().Where(s => s.EmpleadoId == Id && s.AnuladaEn == null && s.Dias > 0 && s.Hasta >= hoy)
            .OrderBy(s => s.Desde).FirstOrDefaultAsync();
        var numero = Empleado.NumeroReloj;
        EstadoRelojes = (await db.RelojEnrolados.AsNoTracking().Where(x => x.NumeroReloj == numero && x.Reloj!.Activo)
                .Select(x => new { x.Reloj!.Nombre, Bloqueado = db.RelojBloqueos.Where(b => b.RelojId == x.RelojId && b.NumeroReloj == numero).Select(b => (DateTime?)b.BloqueadoEn).FirstOrDefault() })
                .OrderBy(x => x.Nombre).ToListAsync())
            .Select(x => (x.Nombre, x.Bloqueado)).ToList();
        var pt = await db.PlantillasBiometricas.AsNoTracking().FirstOrDefaultAsync(p => p.EmpleadoId == Id && p.Tipo == TipoPlantilla.Tarjeta && p.Indice == 0);
        Tarjeta = pt != null && pt.Datos.Length >= 4 ? unchecked((uint)PlantillaTexto.AValores(pt.Datos)[0]) : null;
        var haceUnMes = DateTime.Now.AddDays(-30);
        PedidosTarjeta = (await db.RelojTarjetas.AsNoTracking().Include(x => x.Reloj)
                .Where(x => x.EmpleadoId == Id && !x.Cancelado && (x.GrabadaEn == null || x.PedidoEn > haceUnMes)).OrderByDescending(x => x.PedidoEn).ToListAsync())
            .GroupBy(x => x.RelojId).Select(g => g.First()).OrderBy(x => x.Reloj!.Nombre).ToList();
        if (PuedeCorregir)
        {
            var conEl = await db.RelojEnrolados.Where(x => x.NumeroReloj == numero).Select(x => x.RelojId)
                .Union(db.EmpleadoRelojes.Where(x => x.EmpleadoId == Id).Select(x => x.RelojId)).ToListAsync();
            RelojesTarjeta = (await db.Relojes.AsNoTracking().Where(r => r.Activo && r.DescargaDirecta && r.Tipo == TipoReloj.Hf19n)
                    .OrderBy(r => r.Nombre).Select(r => new { r.Id, r.Nombre }).ToListAsync())
                .Select(r => (r.Id, r.Nombre, conEl.Contains(r.Id))).ToList();
        }
        return true;
    }
}
