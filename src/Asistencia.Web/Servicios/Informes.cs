using System.Globalization;
using System.Text;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <param name="SinPeriodo">Mira la situacion de hoy (y lo que viene), no un periodo pasado: no pide fechas.</param>
/// <param name="Calendario">Fechas del calendario (cumpleaños), no dias trabajados: por defecto el mes entero y hasta un año por consulta.</param>
/// <param name="Liquidacion">Informe de horas a liquidar: por defecto, el ultimo periodo de liquidacion cerrado (del 28 al 27).</param>
/// <param name="Movimientos">Pide si se quieren las altas, las bajas o ambas.</param>
public sealed record DefinicionInforme(string Clave, string Titulo, string Descripcion, string Icono, bool PorDefectoAyer, bool Disponible = true, bool SinPeriodo = false,
    bool Calendario = false, bool Liquidacion = false, bool Movimientos = false);

/// <param name="Buscar">Legajo, numero de reloj o apellido (opcional).</param>
/// <param name="Movimiento">"altas", "bajas" o null (ambas), en el informe de altas y bajas.</param>
public sealed record ParametrosInforme(DateOnly Desde, DateOnly Hasta, int? SectorId, string? Buscar = null, string? Movimiento = null);

/// <summary>Un dia de la planilla por legajo: fichadas, horas por concepto, nocturnas y observaciones.</summary>
/// <param name="Minutos">Horas del dia por concepto; las del 50, enteras (antes de descontarles lo que debe).</param>
/// <param name="Debe">Lo que le falto ese dia para su teorico (dia corto, falta, sabado compensable): se resta de las del 50.</param>
/// <param name="Saldo">Como viene el periodo al cierre del dia: las del 50 acumuladas menos lo que debe (negativo = debe).</param>
public sealed record PlanillaDia(DateOnly Fecha, string Fichadas, IReadOnlyDictionary<int, int> Minutos, int Nocturnos, string Observacion, string Css,
    int Debe = 0, int Saldo = 0);

/// <summary>La hoja de una persona: todos los dias del periodo y los totales.</summary>
/// <param name="DebeAlCierre">Lo que queda debiendo al final del periodo, despues de cubrir con sus extras (como el Detalle de horas extras).</param>
public sealed record PlanillaPersona(Empleado Empleado, string? Horario, List<PlanillaDia> Dias, Dictionary<int, int> Totales, int Nocturnos,
    int DiasTrabajados, int Ausencias, int ConNovedad, int ACorregir, int DebeAlCierre = 0)
{
    public int Falto => Dias.Sum(d => d.Debe);
    /// <summary>Saldo al cierre: las del 50 menos todo lo que debe (el neto de la Planilla de horas extras).</summary>
    public int SaldoAlCierre => Dias.Count > 0 ? Dias[^1].Saldo : 0;
}

public sealed record Planilla(List<Concepto> Conceptos, List<PlanillaPersona> Personas);

/// <summary>Enlace de una celda o de un total del informe a otra pantalla (Url.Page con esos valores de ruta).</summary>
public sealed record EnlaceInforme(string Pagina, object Ruta);

/// <summary>Atajo para resolver la fila sin salir del informe: abre la carga del dia (novedad, fichada o salida).</summary>
public sealed record ResolverFila(int EmpleadoId, string Nombre, DateOnly Fecha, string Pestana, string Ayuda);

/// <summary>Resultado de un informe: una tabla simple que se muestra, se exporta a Excel o se envia por correo.</summary>
public sealed class TablaInforme
{
    public required string Titulo { get; init; }
    public required string Periodo { get; init; }
    public required string[] Columnas { get; init; }
    public HashSet<int> ColumnasNumericas { get; init; } = [];
    public List<string[]> Filas { get; } = [];
    public List<string> Resumen { get; } = [];
    /// <summary>Solo en pantalla (no van al Excel ni al correo): enlaces por (fila, columna) y por total del resumen.</summary>
    public Dictionary<(int Fila, int Columna), EnlaceInforme> Enlaces { get; } = [];
    public Dictionary<int, EnlaceInforme> EnlacesResumen { get; } = [];
    /// <summary>Por fila: el atajo para resolverla desde el informe (null si no corresponde).</summary>
    public List<ResolverFila?> Resolver { get; } = [];

    /// <summary>CSV para Excel (UTF-8 con BOM, separador punto y coma, como lo abre Excel en español).</summary>
    public byte[] Csv()
    {
        static string Celda(string v) => v.Contains(';') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', Columnas.Select(Celda)));
        foreach (var f in Filas) sb.AppendLine(string.Join(';', f.Select(Celda)));
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }
}

/// <summary>Catalogo y generacion de informes. Lo usan la pantalla de Informes y el envio programado por correo.</summary>
public sealed class GeneradorInformes(AsistenciaContext db, EstadoDia estado, ConfiguracionSistema configuracion, LiquidacionHoras liquidacion)
{
    public static readonly DefinicionInforme[] Catalogo =
    [
        new("resumen", "Resumen del día", "Por sector: cuántos vinieron, cuántos faltaron y a cuántos les falta una fichada.", "dia", true),
        new("ausencias", "Ausencias", "Quién no vino y qué días, sin contar feriados, francos ni justificados.", "falta", false),
        new("incompletas", "Fichadas incompletas", "Días en los que falta una entrada o una salida: lo que hay que corregir.", "alerta", false),
        new("horas", "Horas trabajadas", "Total de horas por persona en el período, con días trabajados y promedio.", "reloj", false),
        new("licencias", "Licencias y novedades", "Vacaciones, certificados y licencias del período, con la cantidad de días.", "calendario", false),
        new("salidas", "Salidas justificadas", "Salidas durante el día cargadas como médico, trámite, etc.", "lista", false),
        new("correcciones", "Correcciones de fichadas", "Quién agregó o anuló fichadas, cuándo y por qué.", "llave", false),
        new("sinactividad", "Personas sin actividad", "Activos que no fichan hace meses: candidatos a dar de baja.", "personas", false, SinPeriodo: true),
        new("contratos", "Vencimientos de contratos", "Lo que hay que decidir, consultar o evaluar, y lo que vence en los próximos 60 días: para recibirlo por correo.", "calendario", false, SinPeriodo: true),
        new("anomalias", "Datos a corregir", "Todo lo incongruente del padrón, las vacaciones y los relojes, con el enlace para corregirlo.", "alerta", false, SinPeriodo: true),
        new("posiblesbajas", "Posibles bajas", "Activos que dejaron de fichar y no tienen una licencia o novedad que lo justifique.", "falta", false, SinPeriodo: true),
        new("tardanzas", "Llegadas tarde", "Requiere definir el horario de entrada esperado de cada sector.", "reloj", false, Disponible: false),
        new("extras", "Horas a liquidar", "Normales, extras al 50 %, al 100 % y feriado por persona, calculadas con el horario de cada una.", "reloj", false, Liquidacion: true),
        new("nocturnas", "Horas nocturnas", "Horas trabajadas de noche (21 a 05) por persona, para el plus nocturno. Ya no hay que contarlas a mano.", "reloj", false, Liquidacion: true),
        new("extrasdetalle", "Horas a liquidar, día por día", "El detalle de cada día con sus fichadas y horas: reemplaza la planilla impresa.", "lista", false, Liquidacion: true),
        new("planillaextras", "Planilla de horas extras", "Por persona, las horas al 50 y al 100 del período ya netas de los sábados compensables y de lo que debe, como la planilla de RRHH.", "lista", false, Liquidacion: true),
        new("vacaciones", "Vacaciones del período", "Las vacaciones que se toman entre dos fechas, y los días cobrados, compensados o liquidados en esas fechas, con su recibo.", "calendario", false, Calendario: true),
        new("altasbajas", "Altas y bajas", "Quién ingresó y quién se fue entre dos fechas, con la fecha real del ingreso o de la baja y el motivo.", "personas", false, Calendario: true, Movimientos: true),
        new("cumpleanos", "Cumpleaños", "Los cumpleaños de los activos entre dos fechas, con la edad que cumplen y su sector.", "calendario", false, Calendario: true),
        new("planilla", "Planilla por legajo", "Una hoja por persona con todos los días del período: fichadas, horas al 50 y al 100, nocturnas, novedades y los totales.", "imprimir", false, Liquidacion: true),
    ];

    public static DefinicionInforme? Buscar(string? clave) => Catalogo.FirstOrDefault(d => d.Clave == clave && d.Disponible);

    private static readonly CultureInfo Ar = new("es-AR");
    private static string Horas(int minutos) => $"{minutos / 60}:{minutos % 60:00}";
    private static string Nombre(Empleado e) => $"{e.Apellido}, {e.Nombre}";
    /// <summary>Filtro de Asistencia del dia con los estados que el resumen cuenta como completos.</summary>
    private static readonly string Completos = string.Join(',', TipoEstado.Ok, TipoEstado.Trabajando, TipoEstado.SinJustificar, TipoEstado.TurnoLargo);

    public async Task<TablaInforme> GenerarAsync(DefinicionInforme def, ParametrosInforme p, IQueryable<Empleado> alcance)
    {
        var empleadosQ = Buscar(alcance.Include(e => e.Seccion).Where(e => p.SectorId == null || e.SeccionId == p.SectorId), p.Buscar);
        var periodo = p.Desde == p.Hasta ? p.Desde.ToString("dddd d/MM/yyyy", Ar) : $"del {p.Desde:dd/MM/yyyy} al {p.Hasta:dd/MM/yyyy}";
        if (p.SectorId != null) periodo += " · sector " + (await db.Secciones.FindAsync(p.SectorId))?.Descripcion;
        if (!string.IsNullOrWhiteSpace(p.Buscar)) periodo += $" · \"{p.Buscar.Trim()}\"";

        switch (def.Clave)
        {
            case "resumen":
            {
                var empleados = await empleadosQ.Where(e => e.Activo).ToListAsync();
                var filas = await estado.ArmarAsync(empleados, p.Desde, p.Hasta);
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [1, 2, 3, 4, 5, 6],
                    Columnas = ["Sector", "Personas", "Completos", "No vinieron", "Falta fichada", "Justificados", "Feriado o franco"],
                };
                // Cada numero lleva a quienes lo forman: un solo dia, a Asistencia del dia filtrada por ese estado
                // (con + Cargar para resolverlo ahi); un periodo, a los informes de ausencias o fichadas incompletas.
                bool unDia = p.Desde == p.Hasta;
                string fecha = p.Desde.ToString("yyyy-MM-dd");
                EnlaceInforme? Ver(int? sector, string filtro) => unDia
                    ? new("/Dia", new { Fecha = fecha, Seccion = sector, Filtro = filtro })
                    : filtro switch
                    {
                        nameof(TipoEstado.NoVino) => new("/Informes/Ver", new { Informe = "ausencias", Desde = fecha, Hasta = p.Hasta.ToString("yyyy-MM-dd"), Sector = sector }),
                        nameof(TipoEstado.Incompleto) => new("/Informes/Ver", new { Informe = "incompletas", Desde = fecha, Hasta = p.Hasta.ToString("yyyy-MM-dd"), Sector = sector }),
                        _ => null,
                    };
                string[] filtros = [Completos, nameof(TipoEstado.NoVino), nameof(TipoEstado.Incompleto), nameof(TipoEstado.Justificado), $"{TipoEstado.Feriado},{TipoEstado.Franco}"];
                foreach (var g in filas.GroupBy(f => f.Empleado.SeccionId).OrderBy(g => g.First().Empleado.Seccion?.Descripcion ?? "Sin sector"))
                {
                    t.Filas.Add([g.First().Empleado.Seccion?.Descripcion ?? "Sin sector", g.Select(f => f.Empleado.Id).Distinct().Count().ToString(),
                        g.Count(f => f.Estado is TipoEstado.Ok or TipoEstado.Trabajando or TipoEstado.SinJustificar or TipoEstado.TurnoLargo).ToString(),
                        g.Count(f => f.Estado == TipoEstado.NoVino).ToString(),
                        g.Count(f => f.Estado == TipoEstado.Incompleto).ToString(),
                        g.Count(f => f.Estado == TipoEstado.Justificado).ToString(),
                        g.Count(f => f.Estado is TipoEstado.Feriado or TipoEstado.Franco).ToString()]);
                    int fila = t.Filas.Count - 1;
                    if (g.Key is int sec) t.Enlaces[(fila, 1)] = new("/Empleados", new { Seccion = sec });
                    for (int c = 2; c <= 6; c++)
                        if (t.Filas[fila][c] != "0" && g.Key is int s && Ver(s, filtros[c - 2]) is { } enlace)
                            t.Enlaces[(fila, c)] = enlace;
                }
                int noVinieron = filas.Count(f => f.Estado == TipoEstado.NoVino), faltaFichada = filas.Count(f => f.Estado == TipoEstado.Incompleto);
                t.Resumen.Add($"No vinieron: {noVinieron}");
                if (noVinieron > 0 && Ver(p.SectorId, nameof(TipoEstado.NoVino)) is { } e1) t.EnlacesResumen[0] = e1;
                t.Resumen.Add($"Les falta una fichada: {faltaFichada}");
                if (faltaFichada > 0 && Ver(p.SectorId, nameof(TipoEstado.Incompleto)) is { } e2) t.EnlacesResumen[1] = e2;
                if (filas.Any(f => f.Estado == TipoEstado.SinDatosReloj))
                {
                    t.Resumen.Add($"Sin datos del reloj (no se cuentan como ausencia): {filas.Count(f => f.Estado == TipoEstado.SinDatosReloj)}");
                    if (Ver(p.SectorId, nameof(TipoEstado.SinDatosReloj)) is { } e3) t.EnlacesResumen[2] = e3;
                }
                return t;
            }
            case "ausencias":
            case "incompletas":
            {
                var buscado = def.Clave == "ausencias" ? TipoEstado.NoVino : TipoEstado.Incompleto;
                var empleados = await empleadosQ.Where(e => e.Activo).ToListAsync();
                var filas = (await estado.ArmarAsync(empleados, p.Desde, p.Hasta)).Where(f => f.Estado == buscado)
                    .OrderBy(f => f.Empleado.Apellido).ThenBy(f => f.Empleado.Nombre).ThenBy(f => f.Fecha).ToList();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo,
                    Columnas = buscado == TipoEstado.NoVino ? ["Legajo", "Apellido y nombre", "Sector", "Día"] : ["Legajo", "Apellido y nombre", "Sector", "Día", "Fichadas"],
                };
                foreach (var f in filas)
                {
                    var fila = new List<string> { f.Empleado.Legajo ?? "", Nombre(f.Empleado), f.Empleado.Seccion?.Descripcion ?? "", f.Fecha.ToString("ddd dd/MM/yyyy", Ar) };
                    if (buscado == TipoEstado.Incompleto)
                        fila.Add(string.Join("  ", f.Dia!.Tramos.Select(x => $"{x.Entrada?.FechaHora:HH:mm} a {(x.Salida == null ? "¿?" : x.Salida.FechaHora.ToString("HH:mm"))}")));
                    t.Filas.Add([.. fila]);
                    t.Enlaces[(t.Filas.Count - 1, 1)] = new("/Empleado", new { id = f.Empleado.Id, mes = f.Fecha.ToString("yyyy-MM") });
                    t.Resolver.Add(new(f.Empleado.Id, Nombre(f.Empleado), f.Fecha, buscado == TipoEstado.NoVino ? "novedad" : "fichada", f.AyudaCarga()));
                }
                t.Resumen.Add($"{filas.Count} {(buscado == TipoEstado.NoVino ? "ausencias" : "días incompletos")} de {filas.Select(f => f.Empleado.Id).Distinct().Count()} personas");
                return t;
            }
            case "nocturnas":
            {
                var empleados = await empleadosQ.Where(e => e.Activo || e.FechaBaja >= p.Desde).ToListAsync();
                var dias = await liquidacion.CalcularAsync(empleados, p.Desde, p.Hasta);
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [4, 5, 6],
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Horario", "Noches trabajadas", "Horas nocturnas", "Días a corregir"],
                };
                foreach (var g in dias.GroupBy(d => d.Fila.Empleado).OrderBy(g => g.Key.Apellido).ThenBy(g => g.Key.Nombre))
                {
                    var noct = g.Where(d => d.Horas?.MinutosNocturnos > 0).ToList();
                    if (noct.Count == 0) continue;
                    t.Filas.Add([g.Key.Legajo ?? "", Nombre(g.Key), g.Key.Seccion?.Descripcion ?? "",
                        g.LastOrDefault(d => d.Fila.Horario != null)?.Fila.Horario ?? "", noct.Count.ToString(),
                        LiquidacionHoras.Horas(noct.Sum(d => d.Horas!.MinutosNocturnos)),
                        g.Count(d => d.Horas?.Incompleto == true) is > 0 and var n ? n.ToString() : ""]);
                    t.Enlaces[(t.Filas.Count - 1, 1)] = new("/Empleado", new { id = g.Key.Id, mes = p.Hasta.ToString("yyyy-MM") });
                }
                var cfg = await configuracion.ObtenerAsync();
                t.Resumen.Add($"Horas nocturnas: {LiquidacionHoras.Horas(dias.Sum(d => d.Horas?.MinutosNocturnos ?? 0))} h de {t.Filas.Count} personas");
                t.Resumen.Add($"Franja general: {ConfiguracionSistema.Hora(cfg.NocturnasDesde)} a {ConfiguracionSistema.Hora(cfg.NocturnasHasta)}"
                    + (cfg.NocturnasUnidadMinutos == 60 ? ", horas completas por día" : $", redondeo cada {cfg.NocturnasUnidadMinutos} min"));
                int incompletos = dias.Count(d => d.Horas?.Incompleto == true);
                if (incompletos > 0) t.Resumen.Add($"Atención: {incompletos} días con una fichada faltante no se calcularon.");
                return t;
            }
            case "extras":
            case "extrasdetalle":
            {
                var empleados = await empleadosQ.Where(e => e.Activo || e.FechaBaja >= p.Desde).ToListAsync();
                // Igual que la planilla por legajo y la de extras: periodo cerrado y saldo desde cero el primer dia.
                var dias = await liquidacion.CalcularAsync(empleados, p.Desde, p.Hasta, saldoDesde: p.Desde, porPeriodo: true);
                // Como la planilla por legajo: las horas enteras, y lo que debe aparte (Debe y Saldo).
                var conceptos = liquidacion.Conceptos.Where(c => dias.Any(d => Bruto(d, c.Id) > 0)).ToList();
                int c50 = liquidacion.Conceptos.FirstOrDefault(c => c.Codigo.Equals("hEx50", StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
                int incompletos = dias.Count(d => d.Horas?.Incompleto == true);
                int sinHorario = dias.Sum(d => d.Horas?.MinutosSinHorario ?? 0);
                TablaInforme t;
                if (def.Clave == "extras")
                {
                    t = new TablaInforme
                    {
                        Titulo = def.Titulo, Periodo = periodo,
                        ColumnasNumericas = [.. Enumerable.Range(4, conceptos.Count + 6)],
                        Columnas = ["Legajo", "Apellido y nombre", "Sector", "Horario", "Días trabajados", .. conceptos.Select(c => c.Etiqueta), "Debe", "Saldo 50", "Nocturnas", "Sin horario", "Días a corregir"],
                    };
                    foreach (var g in dias.GroupBy(d => d.Fila.Empleado).OrderBy(g => g.Key.Apellido).ThenBy(g => g.Key.Nombre))
                    {
                        var calc = g.Where(d => d.Horas != null).ToList();
                        if (calc.Count == 0) continue;
                        int debe = g.Sum(DebeDia);
                        t.Filas.Add([g.Key.Legajo ?? "", Nombre(g.Key), g.Key.Seccion?.Descripcion ?? "",
                            g.LastOrDefault(d => d.Fila.Horario != null)?.Fila.Horario ?? "",
                            calc.Count(d => !d.Horas!.Incompleto).ToString(),
                            .. conceptos.Select(c => LiquidacionHoras.Horas(g.Sum(d => Bruto(d, c.Id)))),
                            Debe(debe), Saldo(g.Sum(d => Bruto(d, c50)) - debe),
                            LiquidacionHoras.Horas(calc.Sum(d => d.Horas!.MinutosNocturnos)),
                            LiquidacionHoras.Horas(calc.Sum(d => d.Horas!.MinutosSinHorario)),
                            calc.Count(d => d.Horas!.Incompleto) is > 0 and var n ? n.ToString() : ""]);
                    }
                }
                else
                {
                    t = new TablaInforme
                    {
                        Titulo = def.Titulo, Periodo = periodo,
                        ColumnasNumericas = [.. Enumerable.Range(5, conceptos.Count + 1)],
                        Columnas = ["Legajo", "Apellido y nombre", "Día", "Fichadas", "Estado", .. conceptos.Select(c => c.Etiqueta), "Nocturnas", "Observación"],
                    };
                    foreach (var d in dias.Where(d => d.Horas != null).OrderBy(d => d.Fila.Empleado.Apellido).ThenBy(d => d.Fila.Empleado.Nombre).ThenBy(d => d.Fila.Fecha))
                    {
                        var h = d.Horas!;
                        var obs = new List<string>(h.Notas);
                        if (h.Incompleto) obs.Add("Falta una fichada: corregir antes de liquidar.");
                        if (h.MinutosSinHorario > 0) obs.Add($"{LiquidacionHoras.Horas(h.MinutosSinHorario)} trabajadas en un día sin horario.");
                        if (h.MinutosNoComputados > 0) obs.Add($"{LiquidacionHoras.Horas(h.MinutosNoComputados)} fuera de la franja de extras (no se pagan).");
                        t.Filas.Add([d.Fila.Empleado.Legajo ?? "", Nombre(d.Fila.Empleado), d.Fila.Fecha.ToString("ddd dd/MM", Ar),
                            string.Join("  ", d.Fila.Dia!.Tramos.Select(x => $"{x.Entrada?.FechaHora:HH:mm}-{(x.Salida == null ? "¿?" : x.Salida.FechaHora.ToString("HH:mm"))}")),
                            d.Fila.Texto, .. conceptos.Select(c => LiquidacionHoras.Horas(Bruto(d, c.Id))), LiquidacionHoras.Horas(h.MinutosNocturnos), string.Join(" ", obs)]);
                    }
                }
                foreach (var c in conceptos)
                    t.Resumen.Add($"{c.Etiqueta}: {LiquidacionHoras.Horas(dias.Sum(d => Bruto(d, c.Id)))} h");
                if (dias.Sum(DebeDia) is > 0 and var debeTotal) t.Resumen.Add($"Deben: {LiquidacionHoras.Horas(debeTotal)} h (se restan de las del 50 % en la columna Saldo)");
                if (dias.Sum(d => d.Horas?.MinutosNocturnos ?? 0) is > 0 and var noc) t.Resumen.Add($"Nocturnas (plus): {LiquidacionHoras.Horas(noc)} h");
                if (incompletos > 0) t.Resumen.Add($"Atención: {incompletos} días con una fichada faltante no se calcularon. Corregilos desde el informe \"Fichadas incompletas\".");
                if (sinHorario > 0) t.Resumen.Add($"{LiquidacionHoras.Horas(sinHorario)} h trabajadas en días sin horario: revisar cómo se pagan.");
                return t;
            }
            case "planillaextras":
            {
                // Como la planilla de RRHH ("Detalle horas extras"): el neto del periodo, con el banco de horas arrancando en
                // cero el primer dia. Negativo = lo que debe (en la planilla, "Debe Horas" pasa al mes siguiente).
                var empleados = await empleadosQ.Where(e => e.Activo || e.FechaBaja >= p.Desde).ToListAsync();
                var dias = await liquidacion.CalcularAsync(empleados, p.Desde, p.Hasta, saldoDesde: p.Desde, porPeriodo: true);
                var conceptos = liquidacion.Conceptos.ToDictionary(c => c.Codigo, c => c.Id, StringComparer.OrdinalIgnoreCase);
                int c50 = conceptos.GetValueOrDefault("hEx50"), c100 = conceptos.GetValueOrDefault("hEx100"), cFer = conceptos.GetValueOrDefault("hExFer");
                static string Dec(int minutos) => minutos == 0 ? "0" : (minutos / 60m).ToString("0.##", Ar);
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [2, 3, 4, 5, 6, 7, 8],
                    Columnas = ["Legajo", "Apellido y nombre", "Horas 50%", "Horas 100%", "Feriado (incluido en el 100%)", "Debe horas", "Sábados compensados", "Extras antes de compensar", "Días a corregir", "Sector"],
                };
                int tot50 = 0, tot100 = 0, totDebe = 0;
                foreach (var g in dias.GroupBy(d => d.Fila.Empleado).OrderBy(g => int.TryParse(g.Key.Legajo, out var l) ? l : int.MaxValue))
                {
                    if (g.All(d => d.Horas == null)) continue;
                    var orden = g.OrderBy(d => d.Fila.Fecha).ToList();
                    int pag50 = orden.Sum(d => d.Horas?.Minutos(c50) ?? 0), pag100 = orden.Sum(d => d.Horas?.Minutos(c100) ?? 0);
                    int fer = cFer == 0 ? 0 : orden.Sum(d => d.Horas?.Minutos(cFer) ?? 0);
                    int debe = orden.LastOrDefault(d => d.Saldo != null)?.Saldo!.DeudaDespues ?? 0;
                    int sabados = orden.Sum(d => d.Saldo?.CubiertoSemana ?? 0);
                    int antes = pag50 + pag100 + orden.Sum(d => (d.Saldo?.ParaCompensable ?? 0) + (d.Saldo?.Compensado ?? 0));
                    int neto50 = pag50 - debe; // lo que debe al cierre sale de las del 50 (como en la planilla)
                    // Como la planilla de RRHH: el feriado trabajado se paga al 100 %.
                    tot50 += neto50; tot100 += pag100 + fer; totDebe += debe;
                    t.Filas.Add([g.Key.Legajo ?? "", Nombre(g.Key), Dec(neto50), Dec(pag100 + fer), Dec(fer), Dec(-debe), Dec(sabados), Dec(antes),
                        orden.Count(d => d.Horas?.Incompleto == true) is > 0 and var n ? n.ToString() : "", g.Key.Seccion?.Descripcion ?? ""]);
                }
                t.Resumen.Add($"{t.Filas.Count} personas · al 50 %: {Dec(tot50)} h · al 100 %: {Dec(tot100)} h · deben: {Dec(totDebe)} h");
                t.Resumen.Add("Neto del período (el banco de horas arranca en cero el primer día): el saldo de meses anteriores se suma aparte.");
                return t;
            }
            case "planilla":
            {
                // Para Excel y el correo: las hojas una debajo de otra, con una fila de total por persona.
                var pl = await PlanillaAsync(p, alcance, p.Buscar);
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo,
                    ColumnasNumericas = [.. Enumerable.Range(4, pl.Conceptos.Count + 4)],
                    Columnas = ["Legajo", "Apellido y nombre", "Día", "Fichadas", .. pl.Conceptos.Select(EtiquetaCorta), "Nocturnas", "Debe", "Saldo", "Observaciones"],
                };
                foreach (var pp in pl.Personas)
                {
                    foreach (var d in pp.Dias)
                        t.Filas.Add([pp.Empleado.Legajo ?? "", Nombre(pp.Empleado), d.Fecha.ToString("ddd dd/MM", Ar), d.Fichadas,
                            .. pl.Conceptos.Select(c => LiquidacionHoras.Horas(d.Minutos.GetValueOrDefault(c.Id))), LiquidacionHoras.Horas(d.Nocturnos),
                            Debe(d.Debe), Saldo(d.Saldo), d.Observacion]);
                    t.Filas.Add([pp.Empleado.Legajo ?? "", Nombre(pp.Empleado), "TOTAL", $"{pp.DiasTrabajados} días trabajados",
                        .. pl.Conceptos.Select(c => LiquidacionHoras.Horas(pp.Totales.GetValueOrDefault(c.Id))), LiquidacionHoras.Horas(pp.Nocturnos),
                        Debe(pp.Falto), Saldo(pp.SaldoAlCierre), ResumenPersona(pp)]);
                }
                t.Resumen.Add($"{pl.Personas.Count} personas");
                return t;
            }
            case "vacaciones":
            {
                // Tomas cuyas fechas tocan el periodo; cobros, compensaciones y liquidaciones (sin fechas) por el dia en que se cargaron.
                var ids = await empleadosQ.Select(e => e.Id).ToListAsync();
                var desdeCarga = p.Desde.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime(); // CargadoEn va en UTC
                var hastaCarga = p.Hasta.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
                var periodos = await db.VacacionPeriodos.AsNoTracking().Include(v => v.Empleado!).ThenInclude(e => e.Seccion).Include(v => v.Imputaciones)
                    .Where(v => ids.Contains(v.EmpleadoId) && v.AnuladoEn == null && (v.Tipo == TipoPeriodoVacaciones.Toma
                        ? v.Desde <= p.Hasta && (v.Hasta ?? v.Desde) >= p.Desde
                        : v.CargadoEn >= desdeCarga && v.CargadoEn < hastaCarga))
                    .ToListAsync();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [6],
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Tipo", "Desde", "Hasta", "Días hábiles", "De los años", "Recibo", "Cargado por", "Cargado el"],
                };
                static string TipoTexto(string tipo) => tipo switch
                {
                    TipoPeriodoVacaciones.Toma => "Vacaciones",
                    TipoPeriodoVacaciones.Cobro => "Cobro de días no gozados",
                    TipoPeriodoVacaciones.Compensacion => "Compensación de horas",
                    TipoPeriodoVacaciones.Liquidacion => "Liquidación por baja",
                    _ => tipo,
                };
                foreach (var v in periodos.OrderBy(v => v.Desde ?? DateOnly.FromDateTime(v.CargadoEn)).ThenBy(v => v.Empleado!.Apellido).ThenBy(v => v.Empleado!.Nombre))
                {
                    var e = v.Empleado!;
                    t.Filas.Add([e.Legajo ?? "", Nombre(e), e.Seccion?.Descripcion ?? "", TipoTexto(v.Tipo),
                        v.Desde?.ToString("dd/MM/yyyy") ?? "", v.Hasta?.ToString("dd/MM/yyyy") ?? "", v.DiasHabiles.ToString(),
                        string.Join(", ", v.Imputaciones.OrderBy(x => x.Anio).Select(x => $"{x.Anio}: {x.Dias}")),
                        v.NumeroRecibo ?? "", v.CargadoPor ?? "", v.CargadoEn.ToLocalTime().ToString("dd/MM/yyyy")]);
                    t.Enlaces[(t.Filas.Count - 1, 1)] = new("/Vacaciones/Ficha", new { id = e.Id });
                }
                var tomas = periodos.Where(v => v.Tipo == TipoPeriodoVacaciones.Toma).ToList();
                t.Resumen.Add($"{tomas.Select(v => v.EmpleadoId).Distinct().Count()} personas de vacaciones · {tomas.Sum(v => v.DiasHabiles)} días hábiles");
                foreach (var g in periodos.Where(v => v.Tipo != TipoPeriodoVacaciones.Toma).GroupBy(v => v.Tipo))
                    t.Resumen.Add($"{TipoTexto(g.Key)}: {g.Count()} ({g.Sum(v => v.DiasHabiles)} días)");
                return t;
            }
            case "altasbajas":
            {
                // La fecha real del suceso: el ingreso que lleva RRHH (si no esta, el alta de Cronos) y la fecha de baja cargada.
                bool altas = p.Movimiento != "bajas", bajas = p.Movimiento != "altas";
                var empleados = await empleadosQ.Where(e =>
                        (altas && ((e.FechaIngreso ?? e.FechaAlta) >= p.Desde && (e.FechaIngreso ?? e.FechaAlta) <= p.Hasta))
                        || (bajas && e.FechaBaja >= p.Desde && e.FechaBaja <= p.Hasta))
                    .ToListAsync();
                if (p.Movimiento is "altas" or "bajas") periodo += p.Movimiento == "altas" ? " · solo altas" : " · solo bajas";
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo,
                    Columnas = ["Fecha", "Movimiento", "Legajo", "Apellido y nombre", "CUIL", "Sector", "Ingreso", "Baja", "Motivo de la baja", "Situación hoy"],
                };
                var lista = new List<(DateOnly Fecha, string Tipo, Empleado E)>();
                foreach (var e in empleados)
                {
                    if (altas && e.Ingreso is DateOnly i && i >= p.Desde && i <= p.Hasta) lista.Add((i, "Alta", e));
                    if (bajas && e.FechaBaja is DateOnly b && b >= p.Desde && b <= p.Hasta) lista.Add((b, "Baja", e));
                }
                foreach (var (fecha, tipo, e) in lista.OrderBy(x => x.Fecha).ThenBy(x => x.Tipo).ThenBy(x => x.E.Apellido).ThenBy(x => x.E.Nombre))
                {
                    t.Filas.Add([fecha.ToString("dd/MM/yyyy"), tipo, e.Legajo ?? "", Nombre(e), e.Cuil ?? "", e.Seccion?.Descripcion ?? "", IngresoTexto(e),
                        e.FechaBaja?.ToString("dd/MM/yyyy") ?? "", e.MotivoBaja ?? "", e.Activo ? "Activo" : "De baja"]);
                    t.Enlaces[(t.Filas.Count - 1, 3)] = new("/Empleado", new { id = e.Id });
                }
                if (altas) t.Resumen.Add($"{lista.Count(x => x.Tipo == "Alta")} altas");
                if (bajas) t.Resumen.Add($"{lista.Count(x => x.Tipo == "Baja")} bajas");
                if (altas && lista.Any(x => x.Tipo == "Alta" && x.E.FechaIngreso == null))
                    t.Resumen.Add("Las altas sin ingreso real cargado van con la fecha de alta de Cronos");
                return t;
            }
            case "cumpleanos":
            {
                var empleados = await empleadosQ.Where(e => e.Activo).ToListAsync();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [3],
                    Columnas = ["Día", "Legajo", "Apellido y nombre", "Cumple", "Fecha de nacimiento", "Sector"],
                };
                var lista = new List<(DateOnly Dia, Empleado E, int Edad)>();
                foreach (var e in empleados)
                {
                    if (e.FechaNacimiento is not DateOnly n) continue;
                    for (int anio = p.Desde.Year; anio <= p.Hasta.Year; anio++)
                    {
                        // El 29/2 se festeja el 28/2 en los años que no son bisiestos.
                        var dia = new DateOnly(anio, n.Month, Math.Min(n.Day, DateTime.DaysInMonth(anio, n.Month)));
                        if (dia >= p.Desde && dia <= p.Hasta && anio > n.Year) lista.Add((dia, e, anio - n.Year));
                    }
                }
                foreach (var (dia, e, edad) in lista.OrderBy(x => x.Dia).ThenBy(x => x.E.Apellido).ThenBy(x => x.E.Nombre))
                {
                    t.Filas.Add([dia.ToString("ddd dd/MM", Ar), e.Legajo ?? "", Nombre(e), $"{edad} años", e.FechaNacimiento!.Value.ToString("dd/MM/yyyy"), e.Seccion?.Descripcion ?? ""]);
                    t.Enlaces[(t.Filas.Count - 1, 2)] = new("/Empleado", new { id = e.Id });
                }
                t.Resumen.Add($"{lista.Count} cumpleaños");
                if (empleados.Count(e => e.FechaNacimiento == null) is > 0 and var sinFecha)
                    t.Resumen.Add($"{sinFecha} activos sin fecha de nacimiento cargada: no aparecen");
                return t;
            }
            case "horas":
            {
                var empleados = await empleadosQ.Where(e => e.Activo).ToListAsync();
                var filas = await estado.ArmarAsync(empleados, p.Desde, p.Hasta);
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [3, 4, 5, 6],
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Días trabajados", "Horas", "Promedio por día", "Días incompletos"],
                };
                foreach (var g in filas.GroupBy(f => f.Empleado).OrderBy(g => g.Key.Apellido).ThenBy(g => g.Key.Nombre))
                {
                    var trabajados = g.Where(f => f.Dia is { MinutosTrabajados: > 0 }).ToList();
                    int total = trabajados.Sum(f => f.Dia!.MinutosTrabajados);
                    t.Filas.Add([g.Key.Legajo ?? "", Nombre(g.Key), g.Key.Seccion?.Descripcion ?? "", trabajados.Count.ToString(),
                        Horas(total), trabajados.Count == 0 ? "" : Horas(total / trabajados.Count), g.Count(f => f.Estado == TipoEstado.Incompleto).ToString()]);
                }
                return t;
            }
            case "licencias":
            {
                var ids = empleadosQ.Select(e => e.Id);
                var lista = await db.Novedades.AsNoTracking().Include(n => n.Justificacion).Include(n => n.Empleados).ThenInclude(e => e.Seccion)
                    .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Desde <= p.Hasta && n.Hasta >= p.Desde
                                && n.Empleados.Any(e => ids.Contains(e.Id)))
                    .OrderBy(n => n.Desde).ToListAsync();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo, ColumnasNumericas = [6],
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Motivo", "Desde", "Hasta", "Días en el período", "Comprobante", "Comentario", "Cargó"],
                };
                var idsVisibles = await ids.ToListAsync();
                var idsNovedades = lista.Select(n => n.Id).ToList();
                var conComprobante = (await db.NovedadAdjuntos.Where(a => idsNovedades.Contains(a.NovedadId)).Select(a => a.NovedadId).Distinct().ToListAsync()).ToHashSet();
                foreach (var n in lista)
                    foreach (var e in n.Empleados.Where(e => idsVisibles.Contains(e.Id)).OrderBy(e => e.Apellido))
                    {
                        var ini = n.Desde > p.Desde ? n.Desde : p.Desde;
                        var fin = n.Hasta < p.Hasta ? n.Hasta : p.Hasta;
                        int dias = Enumerable.Range(0, fin.DayNumber - ini.DayNumber + 1)
                            .Count(i => n.DiasSemana[((int)ini.AddDays(i).DayOfWeek + 6) % 7] == '1');
                        t.Filas.Add([e.Legajo ?? "", Nombre(e), e.Seccion?.Descripcion ?? "", EstadoDia.Capitalizar(n.Justificacion?.Descripcion ?? n.Descripcion),
                            n.Desde.ToString("dd/MM/yyyy"), n.Hasta.ToString("dd/MM/yyyy"), dias.ToString(),
                            conComprobante.Contains(n.Id) ? "Sí" : n.Justificacion?.PideComprobante == true ? "Falta" : "", n.Observacion ?? "",
                            n.CronosId != null ? "Cronos" : n.Usuario ?? ""]);
                    }
                t.Resumen.Add($"{t.Filas.Count} novedades de {t.Filas.Select(f => f[0]).Distinct().Count()} personas");
                return t;
            }
            case "salidas":
            {
                var ids = empleadosQ.Select(e => e.Id);
                var desde = p.Desde.ToDateTime(TimeOnly.MinValue);
                var hasta = p.Hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var lista = await db.NovedadesHorarias.AsNoTracking().Include(n => n.Empleado).ThenInclude(e => e!.Seccion).Include(n => n.Justificacion)
                    .Where(n => n.AnuladaEn == null && n.Desde >= desde && n.Desde < hasta && ids.Contains(n.EmpleadoId))
                    .OrderBy(n => n.Desde).ToListAsync();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo,
                    Columnas = ["Día", "Desde", "Hasta", "Apellido y nombre", "Sector", "Motivo", "Comentario", "Cargó"],
                };
                foreach (var n in lista)
                    t.Filas.Add([n.Desde.ToString("ddd dd/MM/yyyy", Ar), n.Desde.ToString("HH:mm"), n.Hasta.ToString("HH:mm"), Nombre(n.Empleado!),
                        n.Empleado!.Seccion?.Descripcion ?? "", n.Justificacion?.Descripcion ?? "", n.Observacion ?? "", n.Usuario]);
                t.Resumen.Add($"{lista.Count} salidas justificadas");
                return t;
            }
            case "correcciones":
            {
                var ids = empleadosQ.Select(e => e.Id);
                var desde = p.Desde.ToDateTime(TimeOnly.MinValue).ToUniversalTime();
                var hasta = p.Hasta.AddDays(1).ToDateTime(TimeOnly.MinValue).ToUniversalTime();
                var lista = await db.FichadasAjustes.AsNoTracking().Include(a => a.Empleado)
                    .Where(a => a.CreadoEn >= desde && a.CreadoEn < hasta && ids.Contains(a.EmpleadoId))
                    .OrderBy(a => a.CreadoEn).ToListAsync();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = periodo,
                    Columnas = ["Cuándo", "Quién", "Apellido y nombre", "Qué se hizo", "Motivo", "Estado"],
                };
                foreach (var a in lista)
                    t.Filas.Add([a.CreadoEn.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), a.Usuario, Nombre(a.Empleado!),
                        a.Tipo == TipoAjuste.Alta ? $"Agregó la fichada del {a.FechaHora:dd/MM HH:mm}" : "Anuló una fichada", a.Motivo,
                        a.AnuladoEn == null ? "Vigente" : $"Deshecha por {a.AnuladoPor}"]);
                t.Resumen.Add($"{lista.Count} correcciones");
                return t;
            }
            case "sinactividad":
            {
                var meses = (await configuracion.ObtenerAsync()).MesesSinActividad;
                var limite = DateTime.Today.AddMonths(-meses);
                var empleados = await empleadosQ.Where(e => e.Activo && !e.NoFicha).ToListAsync();
                var ids = empleados.Select(e => e.Id).ToList();
                var ultimas = (await db.UltimasFichadasAsync(ids)).ToDictionary(x => x.Key, x => (DateTime?)x.Value);
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = $"sin fichar desde hace más de {meses} meses",
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Ingreso", "Última fichada", "Meses sin fichar"], ColumnasNumericas = [5],
                };
                foreach (var e in empleados.Where(e => ultimas.GetValueOrDefault(e.Id) is not DateTime u || u < limite)
                             .OrderBy(e => ultimas.GetValueOrDefault(e.Id) ?? DateTime.MinValue))
                {
                    var u = ultimas.GetValueOrDefault(e.Id);
                    t.Filas.Add([e.Legajo ?? "", Nombre(e), e.Seccion?.Descripcion ?? "", IngresoTexto(e),
                        u?.ToString("dd/MM/yyyy") ?? "nunca", u == null ? "" : (((DateTime.Today - u.Value).Days) / 30).ToString()]);
                }
                t.Resumen.Add($"{t.Filas.Count} personas activas sin fichar desde hace más de {meses} meses");
                return t;
            }
            case "anomalias":
                return await AnomaliasAsync(def, empleadosQ);
            case "contratos":
            {
                var hoy = DateOnly.FromDateTime(DateTime.Today);
                var r = (await configuracion.ObtenerAsync()).ReglasContratos;
                var emps = await empleadosQ.Where(e => e.Activo).ToListAsync();
                var idsC = emps.Select(e => e.Id).ToList();
                var ultimos = (await db.Contratos.AsNoTracking().Where(c => idsC.Contains(c.EmpleadoId)).ToListAsync())
                    .GroupBy(c => c.EmpleadoId).Select(g => g.OrderBy(c => c.Inicio).ThenBy(c => c.Id).Last());
                var porEmp = emps.ToDictionary(e => e.Id);
                // Lo pendiente (decidir, consultar, evaluar) y lo que vence en los proximos 60 dias, para planificar.
                var filasC = ultimos.Select(c => Contratos.Fila(porEmp[c.EmpleadoId], c, r, hoy))
                    .Where(f => f.Pendiente || (f.Estado.Grupo == "vigente" && f.Fin is DateOnly fin && fin <= hoy.AddDays(60)))
                    .OrderBy(f => f.Estado.Grupo == "decidir" ? 0 : 1).ThenBy(f => f.Fin ?? DateOnly.MaxValue).ToList();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = $"al {hoy:dd/MM/yyyy}",
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Modalidad", "Vence", "Estado", "Consulta al encargado", "Evaluación"],
                };
                foreach (var f in filasC)
                {
                    t.Filas.Add([f.Empleado.Legajo ?? "", Nombre(f.Empleado), f.Empleado.Seccion?.Descripcion ?? "", ModalidadContrato.Nombres.GetValueOrDefault(f.Contrato.Modalidad) ?? "",
                        f.Fin?.ToString("dd/MM/yyyy") ?? "", f.Estado.Texto, f.Consulta?.Texto ?? "", f.Evaluacion?.Texto ?? ""]);
                    t.Enlaces[(t.Filas.Count - 1, 1)] = new("/Contratos/Ficha", new { id = f.Empleado.Id });
                }
                t.Resumen.Add($"Para decidir: {filasC.Count(f => f.Estado.Grupo == "decidir")}");
                t.Resumen.Add($"Evaluaciones pendientes: {filasC.Count(f => f.Evaluacion?.Clave == "pendiente")}");
                t.Resumen.Add($"Consultas pendientes: {filasC.Count(f => f.Consulta?.Clave == "pendiente")}");
                t.Resumen.Add($"Vencen en los próximos 60 días: {filasC.Count(f => f.Estado.Grupo == "vigente")}");
                return t;
            }
            case "posiblesbajas":
            {
                // Dias habiles (lunes a viernes, sin feriados del sector) desde la ultima fichada hasta ayer que no
                // cubre ninguna novedad (vacaciones, licencia, certificado...). Se mira como mucho un año atras.
                int umbral = (await configuracion.ObtenerAsync()).DiasPosibleBaja;
                var hoy = DateOnly.FromDateTime(DateTime.Today);
                var ayer = hoy.AddDays(-1);
                var tope = hoy.AddYears(-1);
                var empleados = await empleadosQ.Where(e => e.Activo && !e.NoFicha).ToListAsync();
                var ids = empleados.Select(e => e.Id).ToList();
                var ultimas = await db.UltimasFichadasAsync(ids);
                var novedades = await db.Novedades.AsNoTracking().Include(n => n.Justificacion)
                    .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Hasta >= tope
                                && n.Empleados.Any(e => ids.Contains(e.Id)))
                    .Select(n => new { n.Desde, n.Hasta, n.DiasSemana, Texto = n.Justificacion != null ? n.Justificacion.Descripcion : n.Descripcion,
                                       Empleados = n.Empleados.Select(e => e.Id).ToList() })
                    .ToListAsync();
                var feriados = await db.Feriados.AsNoTracking().Where(f => f.Activo && f.Fecha >= tope && f.Fecha <= ayer).ToListAsync();
                var t = new TablaInforme
                {
                    Titulo = def.Titulo, Periodo = $"al {hoy:dd/MM/yyyy}: {umbral} o más días hábiles sin fichar ni novedad",
                    Columnas = ["Legajo", "Apellido y nombre", "Sector", "Última fichada", "Días hábiles sin justificar", "Última novedad"],
                    ColumnasNumericas = [4],
                };
                var filas = new List<(Empleado E, DateTime? Ultima, int Dias, bool MasDeUnAnio, string Novedad)>();
                foreach (var e in empleados)
                {
                    DateTime? ultima = ultimas.TryGetValue(e.Id, out var u) ? u : null;
                    var desde = ultima is DateTime x ? DateOnly.FromDateTime(x).AddDays(1) : e.FechaIngreso ?? e.FechaAlta ?? tope;
                    bool masDeUnAnio = desde < tope;
                    if (masDeUnAnio) desde = tope;
                    var suyas = novedades.Where(n => n.Empleados.Contains(e.Id)).ToList();
                    int dias = 0;
                    for (var d = desde; d <= ayer; d = d.AddDays(1))
                    {
                        if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                        if (feriados.Any(f => f.Fecha == d && f.AplicaA(e.SeccionId))) continue;
                        int ds = ((int)d.DayOfWeek + 6) % 7;
                        if (suyas.Any(n => n.Desde <= d && n.Hasta >= d && n.DiasSemana[ds] == '1')) continue;
                        dias++;
                    }
                    if (dias < umbral) continue;
                    var ult = suyas.Where(n => n.Desde <= ayer).MaxBy(n => n.Hasta);
                    filas.Add((e, ultima, dias, masDeUnAnio, ult == null ? "" : $"{EstadoDia.Capitalizar(ult.Texto)} hasta el {ult.Hasta:dd/MM/yyyy}"));
                }
                foreach (var f in filas.OrderByDescending(f => f.Dias).ThenBy(f => f.E.Apellido))
                {
                    t.Filas.Add([f.E.Legajo ?? "", Nombre(f.E), f.E.Seccion?.Descripcion ?? "", f.Ultima?.ToString("dd/MM/yyyy") ?? "nunca",
                        f.MasDeUnAnio ? "más de 1 año" : f.Dias.ToString(), f.Novedad]);
                    t.Enlaces[(t.Filas.Count - 1, 1)] = new("/Empleado", new { id = f.E.Id, mes = (f.Ultima ?? DateTime.Today).ToString("yyyy-MM") });
                }
                t.Resumen.Add($"{t.Filas.Count} personas activas con {umbral} o más días hábiles sin fichar y sin novedad que lo justifique");
                return t;
            }
            default:
                throw new ArgumentException("Informe desconocido: " + def.Clave);
        }
    }

    /// <summary>
    /// Datos a corregir: controles de consistencia del padron, las vacaciones, los relojes y los comprobantes. Cada fila
    /// dice que esta mal, donde se corrige (en Asis o, mientras conviva, en Cronos si es un dato que trae Cronos) y enlaza.
    /// </summary>
    private async Task<TablaInforme> AnomaliasAsync(DefinicionInforme def, IQueryable<Empleado> empleadosQ)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var t = new TablaInforme
        {
            Titulo = def.Titulo, Periodo = $"al {hoy:dd/MM/yyyy}",
            Columnas = ["Problema", "Legajo", "Apellido y nombre", "Sector", "Detalle", "Dónde se corrige"],
        };
        var filas = new List<(int Orden, string Problema, Empleado? E, string Detalle, string Donde, EnlaceInforme? Enlace)>();
        void Agregar(int orden, string problema, Empleado? e, string detalle, string donde, EnlaceInforme? enlace) => filas.Add((orden, problema, e, detalle, donde, enlace));
        EnlaceInforme Ficha(Empleado e) => new("/Empleado", new { id = e.Id });
        EnlaceInforme Vac(Empleado e) => new("/Vacaciones/Ficha", new { id = e.Id });

        var activos = await empleadosQ.Where(e => e.Activo).ToListAsync();
        var ids = activos.Select(e => e.Id).ToList();
        var porIdSet = ids.ToHashSet();
        var porIdLista = activos.ToDictionary(e => e.Id);
        var conHorario = (await db.EmpleadoHorarios.Where(x => ids.Contains(x.EmpleadoId) && x.VigenteHasta == null).Select(x => new { x.EmpleadoId, x.Horario!.Activo, x.Horario.Descripcion }).ToListAsync())
            .GroupBy(x => x.EmpleadoId).ToDictionary(g => g.Key, g => g.First());

        foreach (var e in activos)
        {
            if (e.FechaIngreso == null)
                Agregar(1, "Falta el ingreso real", e, e.FechaAlta is DateOnly fa ? $"Solo tiene el alta en Cronos ({fa:dd/MM/yyyy}), que no es el ingreso." : "No tiene ninguna fecha.", "En Asis: ficha de vacaciones", Vac(e));
            else if (e.FechaIngreso > hoy)
                Agregar(1, "Ingreso en el futuro", e, $"Ingreso {e.FechaIngreso:dd/MM/yyyy}.", "En Asis: ficha de vacaciones", Vac(e));
            if (e.FechaReconocida is DateOnly rec && e.FechaIngreso is DateOnly ing && rec > ing)
                Agregar(2, "Antigüedad reconocida posterior al ingreso", e, $"Reconocida {rec:dd/MM/yyyy}, ingreso {ing:dd/MM/yyyy}: la reconocida suele ser anterior.", "En Asis: ficha de vacaciones", Vac(e));
            if (e.SeccionId == null)
                Agregar(3, "Sin sector", e, "No tiene sector asignado.", "En Asis: ficha → Datos", Ficha(e));
            if (!e.NoFicha && !conHorario.ContainsKey(e.Id))
                Agregar(4, "Sin horario", e, "Ficha pero no tiene horario: no se le pueden calcular las horas.", "En Asis: ficha → Cambiar horario", Ficha(e));
            else if (!e.NoFicha && conHorario.TryGetValue(e.Id, out var h) && !h.Activo)
                Agregar(4, "Horario dado de baja", e, $"Tiene asignado {h.Descripcion}, que ya no existe.", "En Asis: ficha → Cambiar horario", Ficha(e));
            if (string.IsNullOrWhiteSpace(e.Legajo))
                Agregar(5, "Sin legajo", e, "No tiene legajo.", "En Asis: ficha → Datos", Ficha(e));
            else if (!e.NoFicha && e.NumeroReloj > 0 && int.TryParse(e.Legajo, out var leg) && leg != e.NumeroReloj)
                Agregar(6, "Número de reloj distinto del legajo", e, $"Legajo {e.Legajo}, ficha con el número {e.NumeroReloj}. Se enrola por legajo.", "En Asis y en el reloj (reenrolar)", Ficha(e));
            if (e.FechaBaja is DateOnly fb && fb < hoy)
                Agregar(3, "Activo con fecha de baja pasada", e, $"Figura activo pero tiene baja el {fb:dd/MM/yyyy}.", "En Asis: ficha → Dar de baja", Ficha(e));
        }
        // CUIL: si faltan pocos, uno por uno; si faltan casi todos (Cronos no lo tiene), una sola fila.
        var sinCuil = activos.Where(e => string.IsNullOrWhiteSpace(e.Cuil)).ToList();
        if (sinCuil.Count > 20)
            Agregar(9, "Sin CUIL", null, $"{sinCuil.Count} de {activos.Count} personas activas no tienen CUIL (ni Cronos ni Bragatex lo tienen para central).", "En Asis: ficha → Datos (o pasar una planilla legajo + CUIL)", null);
        else
            foreach (var e in sinCuil)
                Agregar(9, "Sin CUIL", e, "No tiene CUIL cargado.", "En Asis: ficha → Datos", Ficha(e));
        foreach (var g in activos.Where(e => !string.IsNullOrWhiteSpace(e.Legajo)).GroupBy(e => e.Legajo).Where(g => g.Count() > 1))
            foreach (var e in g)
                Agregar(5, "Legajo repetido", e, $"El legajo {e.Legajo} lo tienen {g.Count()} personas activas.", "En Asis: ficha → Datos", Ficha(e));

        // Novedades superpuestas: dos motivos en el mismo dia (no queda claro cual vale).
        var novedades = (await db.Novedades.AsNoTracking().Include(n => n.Justificacion)
                .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Hasta >= hoy.AddYears(-1))
                .Select(n => new { n.Id, n.Desde, n.Hasta, Motivo = n.Justificacion != null ? n.Justificacion.Descripcion : n.Descripcion, Empleados = n.Empleados.Select(x => x.Id).ToList() })
                .ToListAsync())
            .SelectMany(n => n.Empleados.Where(porIdSet.Contains).Select(emp => (Emp: emp, n.Id, n.Desde, n.Hasta, n.Motivo)))
            .GroupBy(x => x.Emp);
        foreach (var g in novedades)
        {
            var l = g.OrderBy(x => x.Desde).ToList();
            for (int i = 0; i < l.Count; i++)
                for (int j = i + 1; j < l.Count && l[j].Desde <= l[i].Hasta; j++)
                {
                    var a = l[i]; var b = l[j];
                    var e = porIdLista[g.Key];
                    var enlace = new EnlaceInforme("/Empleado", new { id = e.Id, mes = b.Desde.ToString("yyyy-MM") });
                    if (a.Motivo == b.Motivo && a.Desde == b.Desde && a.Hasta == b.Hasta)
                        Agregar(2, "Novedad duplicada", e, $"{EstadoDia.Capitalizar(a.Motivo)} del {a.Desde:dd/MM/yy} al {a.Hasta:dd/MM/yy} está cargada dos veces.",
                            "En Asis: ficha → Novedades del mes → anular una", enlace);
                    else
                        Agregar(2, "Novedades superpuestas", e, $"{EstadoDia.Capitalizar(a.Motivo)} ({a.Desde:dd/MM/yy} al {a.Hasta:dd/MM/yy}) y {EstadoDia.Capitalizar(b.Motivo)} ({b.Desde:dd/MM/yy} al {b.Hasta:dd/MM/yy}).",
                            "En Asis: ficha → Novedades del mes (corregir o anular una)", enlace);
                }
        }

        // Contratos: vencidos sin decision, sin fecha de fin, o que se dejaron vencer y la persona sigue activa.
        var reglasC = (await configuracion.ObtenerAsync()).ReglasContratos;
        foreach (var c in (await db.Contratos.AsNoTracking().Where(x => ids.Contains(x.EmpleadoId)).ToListAsync())
                     .GroupBy(x => x.EmpleadoId).Select(g => g.OrderBy(x => x.Inicio).ThenBy(x => x.Id).Last()))
        {
            var e = porIdLista[c.EmpleadoId];
            var est = Datos.Calculo.CalculoContratos.Estado(c, reglasC, hoy);
            var enlace = new EnlaceInforme("/Contratos/Ficha", new { id = e.Id });
            if (est.Clave == "vencido") Agregar(3, "Contrato vencido sin decisión", e, est.Texto + ".", "En Asis: Contratos → registrar la decisión", enlace);
            else if (est.Clave == "sinfecha") Agregar(3, "Contrato sin fecha de fin", e, $"{ModalidadContrato.Nombres.GetValueOrDefault(c.Modalidad)} sin fecha de vencimiento.", "En Asis: Contratos → corregir el contrato", enlace);
            else if (est.Clave == "finalizado") Agregar(3, "Contrato terminado y sigue activo", e, $"Se dejó vencer el {Datos.Calculo.CalculoContratos.Fin(c, reglasC):dd/MM/yyyy} y no tiene la baja.", "En Asis: ficha → Dar de baja", Ficha(e));
        }

        // Vacaciones: años con saldo negativo (se tomo mas de lo que correspondia).
        var saldos = await db.VacacionSaldos.AsNoTracking().Where(x => ids.Contains(x.EmpleadoId)).ToListAsync();
        var usado = (await db.VacacionImputaciones.AsNoTracking().Where(i => ids.Contains(i.Periodo!.EmpleadoId) && i.Periodo.AnuladoEn == null)
            .Select(i => new { i.Periodo!.EmpleadoId, i.Anio, i.Dias }).ToListAsync())
            .GroupBy(x => (x.EmpleadoId, x.Anio)).ToDictionary(g => g.Key, g => g.Sum(x => x.Dias));
        var porId = activos.ToDictionary(e => e.Id);
        foreach (var s in saldos)
            if (s.Base - usado.GetValueOrDefault((s.EmpleadoId, s.Anio)) is int disp && disp < 0)
                Agregar(7, "Vacaciones en negativo", porId[s.EmpleadoId], $"En {s.Anio} tomó {-disp} días más de los que le corresponden.", "En Asis: ficha de vacaciones → ajustar", Vac(porId[s.EmpleadoId]));

        // "No ficha" que sin embargo ficha (ultimos 30 dias).
        var desde30 = DateTime.Today.AddDays(-30);
        var noFichaQueFichan = await db.FichadasEfectivas.Where(f => f.FechaHora >= desde30 && ids.Contains(f.EmpleadoId))
            .Join(db.Empleados.Where(e => e.NoFicha), f => f.EmpleadoId, e => e.Id, (f, e) => e.Id).Distinct().ToListAsync();
        foreach (var id in noFichaQueFichan)
            Agregar(8, "Marcado \"No ficha\" pero ficha", porId[id], "Tiene fichadas en los últimos 30 días.", "En Asis: ficha → Vuelve a fichar", Ficha(porId[id]));

        // Enrolamientos pendientes hace mas de 7 dias.
        var limite = DateTime.Now.AddDays(-7);
        foreach (var x in await db.EmpleadoRelojes.AsNoTracking().Include(x => x.Reloj)
                     .Where(x => x.EnroladoEn == null && x.PedidoEn < limite && ids.Contains(x.EmpleadoId)).ToListAsync())
            Agregar(8, "Enrolamiento pendiente", porId[x.EmpleadoId], $"Falta enrolarlo en {x.Reloj!.Nombre} (pedido el {x.PedidoEn:dd/MM}).", "En el reloj; después se confirma solo", new("/Enrolamiento", new { id = x.EmpleadoId }));

        // Certificados cargados en Asis sin comprobante (ultimos 90 dias). Los de Cronos nunca tienen archivo.
        var desde90 = hoy.AddDays(-90);
        var sinComprobante = await db.Novedades.AsNoTracking()
            .Where(n => n.AnuladaEn == null && n.CronosId == null && n.Desde >= desde90 && n.Justificacion!.PideComprobante
                        && !db.NovedadAdjuntos.Any(a => a.NovedadId == n.Id))
            .Select(n => new { n.Desde, n.Hasta, Motivo = n.Justificacion!.Descripcion, Empleados = n.Empleados.Select(e => e.Id).ToList() })
            .ToListAsync();
        foreach (var n in sinComprobante)
            foreach (var id in n.Empleados.Where(porId.ContainsKey))
                Agregar(9, "Falta el comprobante", porId[id], $"{EstadoDia.Capitalizar(n.Motivo)} del {n.Desde:dd/MM}{(n.Hasta != n.Desde ? $" al {n.Hasta:dd/MM}" : "")}.", "En Asis: ficha → Novedades del mes → adjuntar",
                    new("/Empleado", new { id, mes = n.Desde.ToString("yyyy-MM") }));

        // Numeros que fichan en los relojes y no son de nadie (ultimos 30 dias): alguien enrolado sin alta.
        var conocidos = db.Empleados.Select(e => e.NumeroReloj);
        var desconocidos = await db.FichadasOriginales.AsNoTracking().Where(f => f.FechaHora >= desde30 && !conocidos.Contains(f.UsuarioIdRaw))
            .GroupBy(f => new { f.UsuarioIdRaw, Reloj = f.Reloj!.Nombre }).Select(g => new { g.Key.UsuarioIdRaw, g.Key.Reloj, Cantidad = g.Count(), Ultima = g.Max(f => f.FechaHora) })
            .ToListAsync();
        // En las sucursales el numero del reloj es el legajo: si es de alguien que todavia figura "No ficha", no es un desconocido,
        // falta habilitar su sector (Configuracion > Sectores > Ficha desde). Va un solo renglon por reloj.
        var legajosNoFicha = (await db.Empleados.AsNoTracking().Where(e => e.NoFicha && e.Legajo != null).Select(e => e.Legajo!).ToListAsync())
            .Select(l => int.TryParse(l, out var n) ? n : 0).Where(n => n > 0).ToHashSet();
        foreach (var g in desconocidos.Where(d => legajosNoFicha.Contains(d.UsuarioIdRaw)).GroupBy(d => d.Reloj).OrderBy(g => g.Key))
            Agregar(8, "Fichan y figuran \"No ficha\"", null, $"{g.Key}: {g.Count()} {(g.Count() == 1 ? "persona ficha" : "personas fichan")} con su legajo y en Asis {(g.Count() == 1 ? "figura" : "figuran")} \"No ficha\" (legajos {string.Join(", ", g.Select(d => d.UsuarioIdRaw).Order().Take(8))}{(g.Count() > 8 ? "…" : "")}).",
                "Habilitar su sector: Configuración → Sectores → Ficha desde", new("/Configuracion/Sectores", new { }));
        foreach (var d in desconocidos.Where(d => !legajosNoFicha.Contains(d.UsuarioIdRaw)).OrderBy(d => d.UsuarioIdRaw))
            Agregar(8, "Ficha alguien que no está en el padrón", null, $"Número {d.UsuarioIdRaw} en {d.Reloj}: {d.Cantidad} fichadas, la última el {d.Ultima:dd/MM HH:mm}.", "Dar de alta (o borrarlo del reloj)", new("/EmpleadoAlta", new { }));

        foreach (var f in filas.OrderBy(f => f.Orden).ThenBy(f => f.Problema).ThenBy(f => f.E?.Apellido))
        {
            t.Filas.Add([f.Problema, f.E?.Legajo ?? "", f.E == null ? "" : Nombre(f.E), f.E?.Seccion?.Descripcion ?? "", f.Detalle, f.Donde]);
            if (f.Enlace != null) t.Enlaces[(t.Filas.Count - 1, f.E == null ? 0 : 2)] = f.Enlace;
        }
        foreach (var g in filas.GroupBy(f => f.Problema).OrderBy(g => g.Min(x => x.Orden)))
            t.Resumen.Add($"{g.Key}: {g.Count()}");
        if (filas.Count == 0) t.Resumen.Add("No se encontró nada para corregir.");
        return t;
    }

    /// <summary>Ingreso real; si todavia no esta cargado, el alta de Cronos rotulada como tal (no es el ingreso).</summary>
    public static string IngresoTexto(Empleado e) =>
        e.FechaIngreso?.ToString("dd/MM/yyyy") ?? (e.FechaAlta is DateOnly fa ? $"(alta en Cronos {fa:dd/MM/yyyy})" : "");

    /// <summary>"Hs Extras 50" -> "Extras 50": mas corto para las columnas de la planilla.</summary>
    public static string EtiquetaCorta(Concepto c) => c.Etiqueta.StartsWith("Hs ", StringComparison.OrdinalIgnoreCase) ? c.Etiqueta[3..] : c.Etiqueta;

    public static string ResumenPersona(PlanillaPersona p) => string.Join(" · ", new[]
    {
        p.Ausencias > 0 ? (p.Ausencias == 1 ? "1 ausencia sin aviso" : $"{p.Ausencias} ausencias sin aviso") : null,
        p.ConNovedad > 0 ? (p.ConNovedad == 1 ? "1 día con novedad" : $"{p.ConNovedad} días con novedad") : null,
        p.ACorregir > 0 ? (p.ACorregir == 1 ? "1 día a corregir" : $"{p.ACorregir} días a corregir") : null,
        p.Falto > p.DebeAlCierre ? $"le faltaron {LiquidacionHoras.Horas(p.Falto)} h: {LiquidacionHoras.Horas(p.Falto - p.DebeAlCierre)} cubiertas con extras" : null,
    }.Where(x => x != null));

    /// <summary>Horas del dia en un concepto antes de descontarles lo que debe (las que cubrieron deuda o el sabado, sumadas).</summary>
    private static int Bruto(DiaLiquidado d, int concepto) => (d.Horas?.Minutos(concepto) ?? 0) + (d.Saldo?.ExtrasUsadas.GetValueOrDefault(concepto) ?? 0);

    /// <summary>Lo que se resta ese dia de las del 50: la deuda del dia mas el sabado compensable entero (tambien lo cubierto en la semana).</summary>
    private static int DebeDia(DiaLiquidado d) => (d.Saldo?.Debe ?? 0) + (d.Saldo?.CubiertoSemana ?? 0);

    /// <summary>Deuda de horas en negativo (−2:30), vacio si no debe.</summary>
    public static string Debe(int minutos) => minutos > 0 ? "−" + LiquidacionHoras.Horas(minutos) : "";

    /// <summary>Saldo con signo: "−3:00" si debe, "0:00" en cero.</summary>
    public static string Saldo(int minutos) => minutos < 0 ? Debe(-minutos) : minutos == 0 ? "0:00" : LiquidacionHoras.Horas(minutos);

    /// <summary>
    /// Planilla por legajo (la "Totales por periodo" de Cronos): todos los dias del periodo de cada persona con sus
    /// fichadas, las horas por concepto ya redondeadas, las nocturnas y lo que hay que saber del dia (novedad,
    /// feriado, ausencia, fichada faltante...). Buscar filtra por legajo, numero de reloj o apellido.
    /// </summary>
    public async Task<Planilla> PlanillaAsync(ParametrosInforme p, IQueryable<Empleado> alcance, string? buscar)
    {
        var q = Buscar(alcance.Include(e => e.Seccion).Where(e => p.SectorId == null || e.SeccionId == p.SectorId), buscar)
            .Where(e => e.Activo || e.FechaBaja >= p.Desde);
        var empleados = await q.OrderBy(e => e.Apellido).ThenBy(e => e.Nombre).ToListAsync();
        // Como el Detalle de horas extras: el saldo arranca en cero el primer dia del periodo y lo que falta se cubre con sus extras.
        var dias = await liquidacion.CalcularAsync(empleados, p.Desde, p.Hasta, saldoDesde: p.Desde, porPeriodo: true);
        // Normales, al 50 y al 100 siempre (aunque el periodo no tenga ninguna), y los demas conceptos si aparecen.
        var fijos = new[] { "hNor", "hEx50", "hEx100" };
        var usados = liquidacion.ConceptosUsados(dias).Select(c => c.Id).ToHashSet();
        var conceptos = liquidacion.Conceptos
            .Where(c => usados.Contains(c.Id) || fijos.Contains(c.Codigo, StringComparer.OrdinalIgnoreCase)).ToList();
        int c50 = liquidacion.Conceptos.FirstOrDefault(c => c.Codigo.Equals("hEx50", StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
        var personas = new List<PlanillaPersona>();
        foreach (var g in dias.GroupBy(d => d.Fila.Empleado.Id))
        {
            var lista = g.OrderBy(d => d.Fila.Fecha).ToList();
            if (lista.All(d => d.Fila.Estado == TipoEstado.NoCorresponde)) continue;
            var filas = new List<PlanillaDia>();
            int saldo = 0;
            foreach (var d in lista)
            {
                var f = d.Fila; var h = d.Horas;
                // Como la planilla de RRHH: las del 50 enteras y, aparte, todo lo que debe el dia (tambien el sabado
                // compensable que cubren las extras de la semana); el saldo es la resta. Al cierre da el neto del periodo.
                var minutos = (h?.Conceptos.Keys ?? Enumerable.Empty<int>()).Concat(d.Saldo?.ExtrasUsadas.Keys ?? Enumerable.Empty<int>()).Distinct().ToDictionary(c => c, c => Bruto(d, c));
                int debe = DebeDia(d);
                saldo += minutos.GetValueOrDefault(c50) - debe;
                var obs = new List<string>();
                if (f.Estado is not (TipoEstado.Ok or TipoEstado.Trabajando or TipoEstado.Franco)) obs.Add(f.Texto);
                if (h != null)
                {
                    obs.AddRange(h.Notas);
                    if (h.MinutosSinHorario > 0) obs.Add($"{LiquidacionHoras.Horas(h.MinutosSinHorario)} en un día sin horario");
                    if (h.MinutosNoComputados > 0) obs.Add($"{LiquidacionHoras.Horas(h.MinutosNoComputados)} fuera de la franja de extras");
                }
                var fichadas = f.Dia == null ? "" : string.Join("  ", f.Dia.Tramos.Select(x =>
                    $"{(x.Entrada == null ? "¿?" : x.Entrada.FechaHora.ToString("HH:mm"))}-{(x.Salida == null ? "¿?" : x.Salida.FechaHora.ToString("HH:mm"))}"));
                filas.Add(new PlanillaDia(f.Fecha, fichadas, minutos, h?.MinutosNocturnos ?? 0,
                    string.Join(". ", obs.Where(o => !string.IsNullOrWhiteSpace(o)).Distinct()), f.Css, debe, saldo));
            }
            var calc = lista.Where(d => d.Horas != null).ToList();
            personas.Add(new PlanillaPersona(lista[0].Fila.Empleado, lista.LastOrDefault(d => d.Fila.Horario != null)?.Fila.Horario, filas,
                conceptos.ToDictionary(c => c.Id, c => filas.Sum(x => x.Minutos.GetValueOrDefault(c.Id))), calc.Sum(d => d.Horas!.MinutosNocturnos),
                calc.Count(d => !d.Horas!.Incompleto && d.Fila.Dia!.MinutosTrabajados > 0),
                lista.Count(d => d.Fila.Estado == TipoEstado.NoVino),
                lista.Count(d => d.Fila.Estado is TipoEstado.Justificado or TipoEstado.FichoConNovedad),
                lista.Count(d => d.Fila.Estado is TipoEstado.Incompleto or TipoEstado.TurnoLargo or TipoEstado.SinJustificar),
                lista.LastOrDefault(d => d.Saldo != null)?.Saldo!.DeudaDespues ?? 0));
        }
        return new Planilla(conceptos, personas.OrderBy(x => x.Empleado.Apellido).ThenBy(x => x.Empleado.Nombre).ToList());
    }

    /// <summary>Filtra por legajo o numero de reloj (si es un numero) o por apellido y nombre.</summary>
    private static IQueryable<Empleado> Buscar(IQueryable<Empleado> q, string? buscar)
    {
        if (string.IsNullOrWhiteSpace(buscar)) return q;
        var b = buscar.Trim();
        return int.TryParse(b, out var n)
            ? q.Where(e => e.NumeroReloj == n || e.Legajo == n.ToString("D5"))
            : q.Where(e => EF.Functions.ILike(e.Apellido + " " + e.Nombre, "%" + b + "%"));
    }

    /// <summary>
    /// El ultimo periodo de liquidacion cerrado, con el dia de inicio de Configuracion (28: el 29/10 o el 15/11, del 28/09 al
    /// 27/10; 1: el mes calendario anterior).
    /// </summary>
    public static (DateOnly Desde, DateOnly Hasta) UltimoPeriodoLiquidacion(DateOnly hoy, int inicio)
    {
        var enCurso = InicioPeriodoEnCurso(hoy, inicio);
        return (enCurso.AddMonths(-1), enCurso.AddDays(-1));
    }

    /// <summary>El dia en que empezo el periodo de liquidacion en curso.</summary>
    /// <summary>Dia de inicio del periodo de una asignacion: el suyo o, si no tiene (o es "Todas"), el general.</summary>
    public static async Task<int> InicioPeriodoAsync(AsistenciaContext db, int general, int? asignacionId) =>
        asignacionId is int id && await db.Asignaciones.AsNoTracking().Where(a => a.Id == id).Select(a => a.InicioPeriodo).FirstOrDefaultAsync() is int propio
            ? Math.Clamp(propio, 1, 28) : general;

    public static DateOnly InicioPeriodoEnCurso(DateOnly hoy, int inicio)
    {
        var d = new DateOnly(hoy.Year, hoy.Month, Math.Clamp(inicio, 1, 28));
        return hoy >= d ? d : d.AddMonths(-1);
    }

    /// <summary>
    /// Periodo que cubre un envio programado: ayer, la semana anterior o el mes anterior (los de liquidacion, el ultimo
    /// periodo cerrado del 28 al 27).
    /// </summary>
    public static ParametrosInforme PeriodoDeEnvio(InformeProgramado prog, DateTime momento, int inicioPeriodo)
    {
        var hoy = DateOnly.FromDateTime(momento);
        if (prog.Frecuencia == Frecuencia.Mensual && Buscar(prog.Informe) is { Liquidacion: true })
        {
            var (d, h) = UltimoPeriodoLiquidacion(hoy, inicioPeriodo);
            return new(d, h, prog.SeccionId);
        }
        return prog.Frecuencia switch
        {
            Frecuencia.Semanal => new(hoy.AddDays(-7), hoy.AddDays(-1), prog.SeccionId),
            Frecuencia.Mensual => new(new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(-1), new DateOnly(hoy.Year, hoy.Month, 1).AddDays(-1), prog.SeccionId),
            _ => new(hoy.AddDays(-1), hoy.AddDays(-1), prog.SeccionId),
        };
    }
}
