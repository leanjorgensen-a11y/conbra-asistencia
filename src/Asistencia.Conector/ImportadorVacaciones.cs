using System.Text.Json;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Importa el modulo de vacaciones de Bragatex RRHH (tablas central_*, exportadas a JSON): fecha reconocida,
/// saldos por año con sus ajustes, tomas y liquidaciones con su imputacion y los recibos firmados.
/// Cruza por legajo. Idempotente: un periodo ya importado (OrigenBragatexId) no se vuelve a cargar y los saldos
/// se actualizan. Cada toma vigente crea su novedad "Vacaciones", salvo que el fichero ya tenga una que la cubra.
/// Quien esta en Bragatex y no en Asis (no usa reloj: administracion, viajantes...) se da de alta como "No ficha",
/// con numero de reloj negativo (nunca coincide con una fichada) y su sector (si no existe, se crea).
/// Sin aplicar, solo informa lo que haria.
/// </summary>
public sealed class ImportadorVacaciones(AsistenciaContext db)
{
    sealed record EmpleadoB(int Id, int Legajo, DateOnly? Ingreso, DateOnly? Reconocida, string? Status, DateOnly? Baja,
        string? Apellido = null, string? Nombre = null, string? Dni = null, string? Seccion = null);
    sealed record SaldoB(int Empleado, int Anio, int Generados, int Antig, string Tipo, DateOnly Acreditacion, int? Ajustado, DateTime? AjustadoEn);
    sealed record PeriodoB(long Id, int Empleado, string Tipo, DateOnly? Desde, DateOnly? Hasta, int Dias, string? Obs, string? Recibo,
        string? Firmado, DateTime Carga, bool Eliminada, DateTime? EliminadaEn);
    sealed record DetalleB(long Periodo, int Anio, int Dias);
    sealed record Archivo(List<EmpleadoB> Empleados, List<SaldoB> Saldos, List<PeriodoB> Periodos, List<DetalleB> Detalle);

    public async Task<string> ImportarAsync(string archivoJson, string? carpetaRecibos, bool aplicar)
    {
        var datos = JsonSerializer.Deserialize<Archivo>(await File.ReadAllTextAsync(archivoJson), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("El archivo está vacío.");
        var porLegajo = (await db.Empleados.Where(e => e.Legajo != null).ToListAsync())
            .GroupBy(e => int.TryParse(e.Legajo, out var l) ? l : -1).Where(g => g.Key > 0)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Activo).First());
        var mapa = new Dictionary<int, Empleado>();
        var sinCruce = new List<int>();
        foreach (var b in datos.Empleados)
            if (porLegajo.TryGetValue(b.Legajo, out var e)) mapa[b.Id] = e; else sinCruce.Add(b.Legajo);

        // Los que no estan en Asis no fichan: se dan de alta asi, con su sector.
        var secciones = await db.Secciones.ToListAsync();
        int altasNoFicha = 0, sectoresNuevos = 0;
        foreach (var b in datos.Empleados.Where(b => !mapa.ContainsKey(b.Id)))
        {
            if (b.Ingreso is not DateOnly ingreso || string.IsNullOrWhiteSpace(b.Apellido)) continue;
            Seccion? sec = null;
            if (!string.IsNullOrWhiteSpace(b.Seccion))
            {
                var nombre = b.Seccion.Trim().ToUpperInvariant();
                sec = secciones.FirstOrDefault(x => string.Equals(x.Descripcion.Trim(), nombre, StringComparison.OrdinalIgnoreCase));
                if (sec == null)
                {
                    sec = new Seccion { Codigo = nombre.Length > 20 ? nombre[..20] : nombre, Descripcion = nombre, SincronizaCronos = false };
                    db.Secciones.Add(sec); secciones.Add(sec); sectoresNuevos++;
                }
            }
            var nuevo = new Empleado
            {
                NumeroReloj = -b.Legajo, Legajo = b.Legajo.ToString("D5"), Apellido = b.Apellido!.Trim().ToUpperInvariant(),
                Nombre = b.Nombre?.Trim().ToUpperInvariant(), Documento = string.IsNullOrWhiteSpace(b.Dni) ? null : b.Dni.Trim(),
                FechaAlta = ingreso, FechaIngreso = ingreso, FechaReconocida = b.Reconocida is DateOnly r && r != ingreso ? r : null, Seccion = sec, NoFicha = true,
                Activo = b.Status != "Baja", FechaBaja = b.Baja, ActivoDesdePanel = b.Status != "Baja",
                EstadoCambiadoPor = "Bragatex", EstadoCambiadoEn = DateTime.UtcNow, CreadoEn = DateTime.UtcNow, ActualizadoEn = DateTime.UtcNow,
            };
            db.Empleados.Add(nuevo);
            mapa[b.Id] = nuevo;
            altasNoFicha++;
        }
        sinCruce = datos.Empleados.Where(b => !mapa.ContainsKey(b.Id)).Select(b => b.Legajo).ToList();

        int documentos = 0;
        int reconocidas = 0, saldosNuevos = 0, saldosActualizados = 0, periodos = 0, yaImportados = 0, novedades = 0, cubiertas = 0, recibos = 0, faltanRecibos = 0;
        foreach (var b in datos.Empleados.Where(b => mapa.ContainsKey(b.Id) && mapa[b.Id].Id != 0))
        {
            var e = mapa[b.Id];
            // El ingreso real es el de Bragatex (el alta de Cronos suele ser la fecha de carga); la reconocida, solo si difiere.
            if (b.Ingreso is DateOnly ing && e.FechaIngreso != ing) e.FechaIngreso = ing;
            // DNI: es propio de Asis (Cronos no lo trae); solo se completa si esta vacio, no pisa una correccion.
            if (string.IsNullOrWhiteSpace(e.Documento) && !string.IsNullOrWhiteSpace(b.Dni)) { e.Documento = b.Dni.Trim(); documentos++; }
            var rec = b.Reconocida is DateOnly r && r != (b.Ingreso ?? e.FechaAlta) ? r : (DateOnly?)null;
            if (e.FechaReconocida != rec) { e.FechaReconocida = rec; reconocidas++; }
        }

        // Las altas nuevas necesitan su Id antes de colgarles saldos y periodos.
        if (aplicar && altasNoFicha > 0) await db.SaveChangesAsync();
        var existentes = await db.VacacionSaldos.ToDictionaryAsync(s => (s.EmpleadoId, s.Anio));
        foreach (var s in datos.Saldos.Where(s => mapa.ContainsKey(s.Empleado)))
        {
            var e = mapa[s.Empleado];
            if (e.Id == 0 || !existentes.TryGetValue((e.Id, s.Anio), out var x))
            {
                x = new VacacionSaldo { Empleado = e, Anio = s.Anio, TipoCalculo = s.Tipo, CalculadoEn = DateTime.UtcNow };
                db.VacacionSaldos.Add(x); if (e.Id != 0) existentes[(e.Id, s.Anio)] = x; saldosNuevos++;
            }
            else saldosActualizados++;
            x.DiasGenerados = s.Generados; x.AntiguedadAnios = s.Antig; x.TipoCalculo = s.Tipo; x.FechaAcreditacion = s.Acreditacion;
            x.DiasAjustado = s.Ajustado;
            x.AjustadoEn = s.Ajustado == null ? null : DateTime.SpecifyKind(s.AjustadoEn ?? DateTime.Now, DateTimeKind.Local).ToUniversalTime();
            x.AjustadoPor = s.Ajustado == null ? null : "Bragatex";
        }

        var importados = (await db.VacacionPeriodos.Where(p => p.OrigenBragatexId != null).Select(p => p.OrigenBragatexId!.Value).ToListAsync()).ToHashSet();
        var vacaciones = await db.Justificaciones.FirstOrDefaultAsync(j => j.Descripcion == "VACACIONES");
        if (vacaciones == null && aplicar)
        {
            vacaciones = db.Justificaciones.Add(new Justificacion { Codigo = "VAC", Descripcion = "VACACIONES", PagaHoras = true }).Entity;
            await db.SaveChangesAsync();
        }
        foreach (var p in datos.Periodos.Where(p => mapa.ContainsKey(p.Empleado)).OrderBy(p => p.Id))
        {
            if (importados.Contains(p.Id)) { yaImportados++; continue; }
            var e = mapa[p.Empleado];
            var periodo = new VacacionPeriodo
            {
                Empleado = e, Tipo = p.Tipo == "Liquidacion" ? TipoPeriodoVacaciones.Liquidacion : TipoPeriodoVacaciones.Toma,
                Desde = p.Desde, Hasta = p.Hasta, DiasHabiles = p.Dias, Observacion = p.Obs, NumeroRecibo = p.Recibo,
                CargadoPor = "Bragatex", CargadoEn = DateTime.SpecifyKind(p.Carga, DateTimeKind.Local).ToUniversalTime(), OrigenBragatexId = p.Id,
                AnuladoEn = p.Eliminada ? DateTime.SpecifyKind(p.EliminadaEn ?? p.Carga, DateTimeKind.Local).ToUniversalTime() : null,
                AnuladoPor = p.Eliminada ? "Bragatex" : null,
                Imputaciones = datos.Detalle.Where(d => d.Periodo == p.Id).Select(d => new VacacionImputacion { Anio = d.Anio, Dias = d.Dias }).ToList(),
            };
            // La toma vigente justifica esos dias en el fichero (si Cronos ya tiene la novedad cargada, no se duplica).
            if (!p.Eliminada && p.Desde is DateOnly desde && p.Hasta is DateOnly hasta && vacaciones != null)
            {
                bool cubierta = e.Id != 0 && await db.Novedades.AnyAsync(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null
                    && n.JustificacionId == vacaciones.Id && n.Desde <= desde && n.Hasta >= hasta && n.Empleados.Any(x => x.Id == e.Id));
                if (cubierta) cubiertas++;
                else
                {
                    periodo.Novedad = new Novedad
                    {
                        Tipo = TipoNovedad.Justificacion, Descripcion = "VACACIONES", Desde = desde, Hasta = hasta, DiasSemana = "1111111",
                        JustificacionId = vacaciones.Id, Observacion = $"Vacaciones ({p.Dias} días hábiles, Bragatex {p.Recibo})",
                        Usuario = "Bragatex", CreadoEn = DateTime.UtcNow, SincronizaCronos = false, Empleados = [e],
                    };
                    novedades++;
                }
            }
            db.VacacionPeriodos.Add(periodo);
            periodos++;
            if (p.Firmado != null)
            {
                var ruta = carpetaRecibos == null ? null : Path.Combine(carpetaRecibos, Path.GetFileName(p.Firmado));
                if (ruta != null && File.Exists(ruta))
                {
                    var ext = Path.GetExtension(ruta).ToLowerInvariant();
                    db.VacacionRecibos.Add(new VacacionRecibo
                    {
                        Periodo = periodo, Nombre = Path.GetFileName(ruta), Contenido = await File.ReadAllBytesAsync(ruta), SubidoPor = "Bragatex", SubidoEn = DateTime.UtcNow,
                        TipoContenido = ext switch { ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", _ => "application/octet-stream" },
                    });
                    recibos++;
                }
                else faltanRecibos++;
            }
        }
        if (aplicar) await db.SaveChangesAsync();

        return $"""
            {(aplicar ? "IMPORTADO" : "SIMULACION (no se guardo nada; agregar --aplicar para importar)")}
            Empleados en Bragatex: {datos.Empleados.Count}; cruzan con Asis por legajo: {mapa.Count - altasNoFicha}; altas nuevas "No ficha": {altasNoFicha} (sectores nuevos: {sectoresNuevos}); sin datos para el alta: {sinCruce.Count}
            Antiguedad reconocida distinta del ingreso (cambios): {reconocidas}
            Documentos completados: {documentos}
            Saldos: {saldosNuevos} nuevos, {saldosActualizados} actualizados
            Periodos: {periodos} nuevos ({yaImportados} ya estaban importados)
            Novedades "Vacaciones" creadas en el fichero: {novedades}; tomas que el fichero ya tenia cubiertas: {cubiertas}
            Recibos firmados: {recibos} importados, {faltanRecibos} sin archivo
            Legajos sin datos para el alta: {string.Join(", ", sinCruce.Order())}
            """;
    }
}
