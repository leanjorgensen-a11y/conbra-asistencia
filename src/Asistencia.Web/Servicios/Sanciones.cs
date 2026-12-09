using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>Los datos de una sancion tal como se cargan en el formulario.</summary>
public sealed record DatosSancion(string Tipo, DateOnly Fecha, string? Motivo, string? Texto, int Dias, DateOnly? Desde, DateOnly? Hasta);

/// <summary>
/// Sanciones disciplinarias (llamado de atencion, apercibimiento, suspension). Las que llevan dias crean la novedad
/// "SUSPENSION" en el fichero: el "hasta" se calcula contando dias corridos desde el
/// "desde", salvo que se indique. No pisa otra novedad: si esos dias ya tienen una, avisa.
/// </summary>
public sealed class Sanciones(AsistenciaContext db, Alcance alcance)
{
    public const string JustificacionDescripcion = "SUSPENSION";

    public async Task<List<Sancion>> DeAsync(int empleadoId) =>
        await db.Sanciones.AsNoTracking().Include(s => s.Documento).Where(s => s.EmpleadoId == empleadoId)
            .OrderByDescending(s => s.Fecha).ThenByDescending(s => s.Id).ToListAsync();

    /// <summary>Hasta: el ultimo de los N dias corridos desde "desde" (cuentan sabados, domingos y feriados).</summary>
    public static DateOnly CalcularHasta(DateOnly desde, int dias) => desde.AddDays(Math.Max(dias, 1) - 1);

    public async Task<(Sancion? Sancion, string? Error)> GuardarAsync(Empleado e, DatosSancion datos, Sancion? existente = null)
    {
        if (!TipoSancion.Nombres.ContainsKey(datos.Tipo)) return (null, "Elegí el tipo de sanción.");
        var motivo = Limpio(datos.Motivo);
        if (motivo == null) return (null, "Escribí el motivo (una línea, para las listas).");
        if (datos.Dias < 0 || datos.Dias > 60) return (null, "Los días tienen que estar entre 0 y 60.");
        DateOnly? desde = null, hasta = null;
        if (datos.Dias > 0)
        {
            if (datos.Desde is not DateOnly d) return (null, "Indicá desde qué día corren los días de suspensión.");
            desde = d;
            hasta = datos.Hasta ?? CalcularHasta(d, datos.Dias);
            if (hasta < desde) return (null, "La fecha 'hasta' no puede ser anterior a 'desde'.");
            if (hasta.Value.DayNumber - d.DayNumber > 90) return (null, "Los días de suspensión no pueden ocupar más de 90 días corridos.");
            // Otra novedad en esos dias: no se pisa sin querer.
            var otra = await db.Novedades.AsNoTracking().Include(n => n.Justificacion)
                .Where(n => n.Tipo == TipoNovedad.Justificacion && n.AnuladaEn == null && n.Desde <= hasta && n.Hasta >= desde
                            && n.Empleados.Any(x => x.Id == e.Id) && n.Id != (existente != null ? existente.NovedadId ?? 0 : 0))
                .FirstOrDefaultAsync();
            if (otra != null)
                return (null, $"Esos días ya tienen {EstadoDia.Capitalizar(otra.Justificacion?.Descripcion ?? otra.Descripcion)} del {otra.Desde:dd/MM/yyyy} al {otra.Hasta:dd/MM/yyyy}: corregila primero en la ficha del empleado.");
        }

        var s = existente ?? new Sancion { EmpleadoId = e.Id, Tipo = datos.Tipo, Motivo = motivo, CargadoPor = alcance.NombreUsuario, CargadoEn = DateTime.UtcNow };
        if (existente != null) { s.ModificadoPor = alcance.NombreUsuario; s.ModificadoEn = DateTime.UtcNow; }
        s.Tipo = datos.Tipo; s.Fecha = datos.Fecha; s.Motivo = motivo; s.Texto = Limpio(datos.Texto);
        s.Dias = datos.Dias; s.Desde = desde; s.Hasta = hasta;

        // La novedad del fichero acompaña a los dias.
        var novedad = s.NovedadId is int nid ? await db.Novedades.FirstOrDefaultAsync(n => n.Id == nid && n.AnuladaEn == null) : null;
        var observacion = $"{TipoSancion.Nombres[s.Tipo]}: {s.Dias} {(s.Dias == 1 ? "día" : "días")} de suspensión. {motivo}";
        if (observacion.Length > 200) observacion = observacion[..200];
        if (s.Dias > 0)
        {
            if (novedad == null)
            {
                novedad = new Novedad
                {
                    Tipo = TipoNovedad.Justificacion, Descripcion = JustificacionDescripcion, DiasSemana = "1111111",
                    JustificacionId = await JustificacionAsync(), Usuario = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow, SincronizaCronos = false,
                    Empleados = [await db.Empleados.FirstAsync(x => x.Id == e.Id)],
                };
                s.Novedad = novedad;
            }
            novedad.Desde = desde!.Value; novedad.Hasta = hasta!.Value; novedad.Observacion = observacion;
        }
        else if (novedad != null)
        {
            novedad.AnuladaEn = DateTime.UtcNow; novedad.AnuladaPor = alcance.NombreUsuario;
            s.NovedadId = null;
        }
        if (existente == null) db.Sanciones.Add(s);
        await db.SaveChangesAsync();
        if (s.Dias > 0 || existente != null) await Asistencia.Datos.Calculo.PlanBloqueos.RevisarYaAsync(db);
        return (s, null);
    }

    /// <summary>Anula la sancion (queda en el historial) y la novedad de sus dias.</summary>
    public async Task AnularAsync(Sancion s, string motivo)
    {
        s.AnuladaEn = DateTime.UtcNow; s.AnuladaPor = alcance.NombreUsuario; s.AnuladaMotivo = motivo.Length > 200 ? motivo[..200] : motivo;
        if (s.NovedadId is int nid && await db.Novedades.FirstOrDefaultAsync(n => n.Id == nid && n.AnuladaEn == null) is { } n)
        {
            n.AnuladaEn = DateTime.UtcNow; n.AnuladaPor = alcance.NombreUsuario;
        }
        await db.SaveChangesAsync();
        if (s.Dias > 0) await Asistencia.Datos.Calculo.PlanBloqueos.RevisarYaAsync(db);
    }

    /// <summary>Guarda (o reemplaza) el documento firmado: foto o PDF, hasta 8 MB.</summary>
    public async Task<string?> SubirDocumentoAsync(Sancion s, IFormFile? archivo)
    {
        var (adj, error) = await Comprobantes.LeerAsync(archivo, alcance.NombreUsuario ?? "");
        if (error != null) return error;
        if (adj == null) return "Elegí el archivo con la sanción firmada.";
        var actual = await db.SancionDocumentos.FirstOrDefaultAsync(d => d.SancionId == s.Id);
        if (actual != null) db.SancionDocumentos.Remove(actual);
        db.SancionDocumentos.Add(new SancionDocumento
        {
            SancionId = s.Id, Nombre = adj.Nombre, TipoContenido = adj.TipoContenido, Contenido = adj.Contenido, Tamano = adj.Tamano,
            SubidoPor = alcance.NombreUsuario, SubidoEn = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return null;
    }

    private async Task<int> JustificacionAsync()
    {
        var j = await db.Justificaciones.FirstOrDefaultAsync(x => x.Descripcion == JustificacionDescripcion)
            ?? await db.Justificaciones.FirstOrDefaultAsync(x => x.Codigo == "SUSP");
        if (j != null) return j.Id;
        // No paga horas: son dias sin goce de sueldo.
        j = db.Justificaciones.Add(new Justificacion { Codigo = "SUSP", Descripcion = JustificacionDescripcion, PagaHoras = false }).Entity;
        await db.SaveChangesAsync();
        return j.Id;
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
