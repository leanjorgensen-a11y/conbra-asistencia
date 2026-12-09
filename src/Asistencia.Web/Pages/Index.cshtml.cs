using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Pages;

public class IndexModel(AsistenciaContext db, Alcance alcance, EstadoDia estado, ConfiguracionSistema configuracion, Servicios.Contratos contratos,
    IAuthorizationService autorizacion) : PageModel
{
    /// <summary>Un dia del grafico: presentes, con novedad, no vinieron y sin datos del reloj (sobre los que les tocaba trabajar).</summary>
    public sealed record DiaGrafico(DateOnly Fecha, int Presentes, int ConNovedad, int NoVino, int SinDatos)
    {
        public int Total => Presentes + ConNovedad + NoVino + SinDatos;
    }

    /// <summary>Algo que viene en los proximos dias: vacaciones que empiezan, contratos que vencen, cumpleaños.</summary>
    public sealed record Proximo(DateOnly Fecha, string Tipo, string Texto, int EmpleadoId, string? Pagina);

    public sealed record EstadoReloj(int Id, string Nombre, string Ip, DateTime? UltimaReloj, DateTime? UltimaCronos,
        bool DescargaDirecta, int IntervaloMinutos, bool ConFranja, DateTime? UltimaDescargaEn, bool UltimaDescargaOk, string? UltimaDescargaResultado, bool ListaRechazada)
    {
        public DateTime? Ultima => UltimaReloj > UltimaCronos || UltimaCronos == null ? UltimaReloj : UltimaCronos;
        public double? HorasSinDatos => Ultima == null ? null : (DateTime.Now - Ultima.Value).TotalHours;
        /// <summary>
        /// Descarga atrasada: no se intento en tres intervalos (minimo una hora), o en un dia si solo se descarga en una franja horaria.
        /// </summary>
        public bool DescargaAtrasada => UltimaDescargaEn == null
            || DateTime.Now - UltimaDescargaEn.Value > (ConFranja ? TimeSpan.FromHours(26) : TimeSpan.FromMinutes(Math.Max(60, 3 * IntervaloMinutos)));
    }

    public int HorasAviso { get; private set; } = 48;
    /// <summary>
    /// Los relojes que descarga este sistema estan bien si la ultima descarga salio bien y no esta atrasada (que nadie fiche
    /// en un reloj de poco uso no es una falla). Los demas (Cronos, CSV): si enviaron fichadas en las ultimas horas de aviso.
    /// </summary>
    public bool AlDia(EstadoReloj r) => r.ListaRechazada ? false : r.DescargaDirecta ? r.UltimaDescargaOk && !r.DescargaAtrasada : r.HorasSinDatos < HorasAviso;
    public static string Hace(TimeSpan t) => t.TotalMinutes < 1 ? "recién" : t.TotalMinutes < 60 ? $"hace {t.TotalMinutes:F0} min"
        : t.TotalHours < 48 ? $"hace {t.TotalHours:F0} h" : $"hace {t.TotalDays:F0} días";

    public List<EstadoReloj> Relojes { get; private set; } = [];
    public int Trabajando { get; private set; }
    public int TodaviaNo { get; private set; }
    /// <summary>Personas del filtro global que no fichan en Asis (para avisar si son todas).</summary>
    public int NoFichan { get; private set; }
    public int Fichan { get; private set; }
    public string Filtro { get; private set; } = "";
    public int EntranMasTarde { get; private set; }
    public bool TieneImagen { get; private set; }
    public int RevisarAyer { get; private set; }
    public int PresentesHoy { get; private set; }
    public int EsperadosHoy { get; private set; }
    public int ConNovedadHoy { get; private set; }
    public List<DiaGrafico> Grafico { get; private set; } = [];
    public List<(string Motivo, int Cantidad)> MotivosHoy { get; private set; } = [];
    public List<Proximo> Proximos { get; private set; } = [];
    public int ContratosPendientes { get; private set; }
    /// <summary>Contratos es de RRHH: los encargados no lo ven.</summary>
    public bool VeContratos { get; private set; }

    private static readonly HashSet<TipoEstado> Presentes =
        [TipoEstado.Ok, TipoEstado.Trabajando, TipoEstado.Incompleto, TipoEstado.TurnoLargo, TipoEstado.SinJustificar, TipoEstado.FichoConNovedad];
    public DateOnly Hoy { get; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Nombre y apellido de quien entro (el de su usuario); si no esta cargado, el usuario.</summary>
    public string Saludo { get; private set; } = "";
    public DateOnly Ayer => Hoy.AddDays(-1);

    public async Task OnGetAsync()
    {
        var idUsuario = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var nombreCompleto = idUsuario == null ? null : await db.Users.Where(u => u.Id == idUsuario).Select(u => u.NombreCompleto).FirstOrDefaultAsync();
        Saludo = string.IsNullOrWhiteSpace(nombreCompleto) ? User.Identity?.Name ?? "" : nombreCompleto.Trim();
        var cfg = await configuracion.ObtenerAsync();
        HorasAviso = cfg.HorasRelojSinDatos;
        TieneImagen = cfg.ImagenBase64 != null;
        Relojes = await db.Database.SqlQuery<EstadoReloj>($"""
            SELECT r.id, r.nombre, r.ip,
                   (SELECT max(f.fecha_hora) FROM fichadas_originales f WHERE f.reloj_id = r.id) AS ultima_reloj,
                   (SELECT max(c.fecha_hora) FROM fichadas_cronos c WHERE c.reloj_id = r.id AND NOT c.borrada_en_cronos) AS ultima_cronos,
                   r.descarga_directa, r.intervalo_minutos, (r.descarga_desde IS NOT NULL AND r.descarga_hasta IS NOT NULL) AS con_franja,
                   r.ultima_descarga_en, r.ultima_descarga_ok, r.ultima_descarga_resultado, r.lista_rechazada
            FROM relojes r WHERE r.activo ORDER BY r.nombre
            """).ToListAsync();
        // Solo los relojes de la asignacion elegida arriba (Central ve los de planta; Sucursales, los de los locales). Un reloj
        // sin asignacion es de todas; con "Todas", se ven todos.
        // Con "Todas", las asignaciones que puede ver (RRHH puede tener solo algunas).
        var asignacionFiltro = (await alcance.FiltroAsync()).Id;
        var asignacionesReloj = asignacionFiltro is int asig ? [asig] : (await alcance.AsignacionesPermitidasAsync()).Select(a => a.Id).ToList();
        if (asignacionFiltro != null || await db.Asignaciones.CountAsync(a => a.Activa) != asignacionesReloj.Count)
        {
            var deLaAsignacion = (await db.Relojes.AsNoTracking().Where(r => r.AsignacionId == null || asignacionesReloj.Contains(r.AsignacionId.Value)).Select(r => r.Id).ToListAsync()).ToHashSet();
            Relojes = Relojes.Where(r => deLaAsignacion.Contains(r.Id)).ToList();
        }

        var empleados = await (await alcance.EmpleadosAsync()).Include(e => e.Seccion).Where(e => e.Activo).ToListAsync();
        NoFichan = empleados.Count(e => e.NoFicha);
        Fichan = empleados.Count - NoFichan;
        Filtro = (await alcance.FiltroAsync()).Nombre;
        var filas = await estado.ArmarAsync(empleados, Hoy.AddDays(-13), Hoy);
        Trabajando = filas.Count(f => f.Fecha == Hoy && f.Estado == TipoEstado.Trabajando);
        TodaviaNo = filas.Count(f => f.Fecha == Hoy && f.Estado == TipoEstado.TodaviaNo);
        EntranMasTarde = filas.Count(f => f.Fecha == Hoy && f.Estado == TipoEstado.EntraMasTarde);
        RevisarAyer = filas.Count(f => f.Fecha == Ayer && f.EsProblema);

        var hoy = filas.Where(f => f.Fecha == Hoy).ToList();
        PresentesHoy = hoy.Count(f => Presentes.Contains(f.Estado));
        ConNovedadHoy = hoy.Count(f => f.Estado == TipoEstado.Justificado);
        EsperadosHoy = PresentesHoy + ConNovedadHoy + TodaviaNo + hoy.Count(f => f.Estado is TipoEstado.NoVino or TipoEstado.SinDatosReloj);
        // En Central, "Esta semana" incluye tambien a las otras asignaciones (Sucursales); el resto de la pantalla, solo la elegida.
        var (filtroId, filtroNombre) = await alcance.FiltroAsync();
        bool esCentral = filtroId != null && filtroNombre.Trim().StartsWith("Central", StringComparison.OrdinalIgnoreCase);
        var otros = esCentral
            ? await (await alcance.PermitidosAsync()).Include(e => e.Seccion).Include(e => e.Asignacion).Where(e => e.Activo && e.AsignacionId != filtroId).ToListAsync()
            : [];
        MotivosHoy = hoy.Where(EsNovedad)
            .GroupBy(f => f.Justificacion!).Select(g => (g.Key, g.Count())).OrderByDescending(x => x.Item2).ToList();
        // Ultimos 14 dias, solo quienes tenian que trabajar (los domingos y feriados quedan afuera); hoy, lo que ya se sabe.
        Grafico = filas.Where(f => f.Laborable && (f.Fecha < Hoy || f.Estado != TipoEstado.TodaviaNo)).GroupBy(f => f.Fecha).OrderBy(g => g.Key)
            .Select(g => new DiaGrafico(g.Key, g.Count(f => Presentes.Contains(f.Estado)), g.Count(f => f.Estado == TipoEstado.Justificado),
                g.Count(f => f.Estado == TipoEstado.NoVino), g.Count(f => f.Estado == TipoEstado.SinDatosReloj)))
            .Where(d => d.Total > 0).ToList();

        // Lo que viene en la semana.
        var todos = empleados.Concat(otros).ToList();
        var ids = todos.Select(e => e.Id).ToList();
        var nombres = _nombres = todos.ToDictionary(e => e.Id, e => $"{e.Apellido}, {e.Nombre}");
        _sectores = todos.Where(e => e.Seccion != null).ToDictionary(e => e.Id, e => e.Seccion!.Descripcion);
        foreach (var e in otros) // los de Sucursales, marcados
            _sectores[e.Id] = string.Join(" · ", new[] { e.Seccion?.Descripcion, e.Asignacion?.Nombre }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var enSemana = Hoy.AddDays(7);
        var tomas = await db.VacacionPeriodos.AsNoTracking()
            .Where(v => ids.Contains(v.EmpleadoId) && v.AnuladoEn == null && v.Tipo == TipoPeriodoVacaciones.Toma && v.Desde >= Hoy && v.Desde <= enSemana)
            .Select(v => new { v.EmpleadoId, Desde = v.Desde!.Value, v.Hasta, v.DiasHabiles }).ToListAsync();
        Proximos.AddRange(tomas.Select(v => new Proximo(v.Desde, "vacaciones",
            $"Empieza vacaciones ({v.DiasHabiles} {(v.DiasHabiles == 1 ? "día" : "días")}{(v.Hasta is DateOnly h ? $", vuelve después del {h:dd/MM}" : "")})", v.EmpleadoId, "/Vacaciones/Ficha")));
        foreach (var e in todos.Where(e => e.FechaNacimiento != null))
        {
            var n = e.FechaNacimiento!.Value;
            for (var d = Hoy; d <= enSemana; d = d.AddDays(1))
                if (d.Month == n.Month && d.Day == n.Day) { Proximos.Add(new(d, "cumple", $"Cumple {d.Year - n.Year} años", e.Id, null)); break; }
        }
        VeContratos = (await autorizacion.AuthorizeAsync(User, Politicas.CorregirFichadas)).Succeeded;
        if (VeContratos)
        {
            var filasContratos = await contratos.ListarAsync(Hoy, todasLasAsignaciones: esCentral);
            // El aviso lleva a Contratos, que muestra solo la asignacion elegida: se cuentan esos.
            ContratosPendientes = filasContratos.Count(f => f.Pendiente && f.Empleado.Activo && (filtroId == null || f.Empleado.AsignacionId == filtroId));
            Proximos.AddRange(filasContratos.Where(f => f.Empleado.Activo && f.Fin is DateOnly fin && fin >= Hoy && fin <= Hoy.AddDays(30) && f.Contrato.Decision == null)
                .Select(f => new Proximo(f.Fin!.Value, "contrato", $"Vence {ModalidadContrato.Nombres.GetValueOrDefault(f.Contrato.Modalidad, f.Contrato.Modalidad).ToLowerInvariant()}", f.Empleado.Id, "/Contratos/Ficha")));
        }
        Proximos = Proximos.Where(p => nombres.ContainsKey(p.EmpleadoId)).OrderBy(p => p.Fecha).ThenBy(p => p.Tipo).Take(30).ToList();
    }

    private static bool EsNovedad(FilaDia f) => f.Justificacion != null && f.Estado is TipoEstado.Justificado or TipoEstado.FichoConNovedad;

    public string Nombre(int id) => _nombres.GetValueOrDefault(id, "");
    private Dictionary<int, string> _nombres = [];
    public string? Sector(int id) => _sectores.GetValueOrDefault(id);
    private Dictionary<int, string> _sectores = [];
}
