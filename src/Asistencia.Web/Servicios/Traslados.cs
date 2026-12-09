using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Historial de asignacion de cada persona (Central, Sucursales...). Un traslado cierra el periodo actual el dia anterior y
/// abre uno nuevo: las fichadas viejas siguen siendo suyas por el periodo viejo y las nuevas por el nuevo. Corregir la
/// asignacion (estaba mal cargada) cambia el periodo actual sin abrir otro. Empleado.AsignacionId es la del periodo abierto.
/// </summary>
public sealed class Traslados(AsistenciaContext db, Alcance alcance)
{
    /// <summary>
    /// Correccion: la asignacion actual estaba mal cargada. Cambia el periodo abierto (o crea uno "desde siempre" si la
    /// persona no tenia historial). No guarda: el que llama cambia Empleado.AsignacionId y hace SaveChanges.
    /// </summary>
    public async Task CorregirAsync(IReadOnlyCollection<int> empleadoIds, int? asignacionId)
    {
        var abiertos = await db.EmpleadoAsignaciones.Where(a => empleadoIds.Contains(a.EmpleadoId) && a.Hasta == null).ToListAsync();
        var ahora = DateTime.UtcNow;
        foreach (var id in empleadoIds)
        {
            var p = abiertos.FirstOrDefault(a => a.EmpleadoId == id);
            if (asignacionId is not int nueva)
            {
                // Sin asignacion: si solo tenia un periodo, el historial queda vacio (sus fichadas se unen solo por numero).
                if (p != null && p.Desde == EmpleadoAsignacion.Siempre) db.EmpleadoAsignaciones.Remove(p);
                continue;
            }
            if (p == null)
                db.EmpleadoAsignaciones.Add(new EmpleadoAsignacion
                {
                    EmpleadoId = id, AsignacionId = nueva, Desde = EmpleadoAsignacion.Siempre, Usuario = alcance.NombreUsuario,
                    CreadoEn = ahora, Observacion = "Asignación corregida",
                });
            else if (p.AsignacionId != nueva)
            {
                p.AsignacionId = nueva; p.Usuario = alcance.NombreUsuario; p.CreadoEn = ahora; p.Observacion = "Asignación corregida";
            }
        }
    }

    /// <summary>Primer periodo de un alta: desde su fecha de alta (las fichadas anteriores de un numero reusado no son suyas).</summary>
    public static void PeriodoInicial(AsistenciaContext db, Empleado e, DateOnly desde, string? usuario)
    {
        if (e.AsignacionId is not int asignacion) return;
        db.EmpleadoAsignaciones.Add(new EmpleadoAsignacion
        {
            Empleado = e, AsignacionId = asignacion, Desde = desde, Usuario = usuario, CreadoEn = DateTime.UtcNow, Observacion = "Alta",
        });
    }

    public sealed record Pedido(int AsignacionId, DateOnly Desde, int? SeccionId, int? HorarioId, string? Observacion);

    /// <summary>
    /// Traslado desde una fecha: cierra la asignacion actual el dia anterior, abre la nueva y, si se indican, cambia el
    /// sector y el horario desde esa misma fecha (si no se elige horario y el sector tiene uno habitual, toma ese).
    /// Devuelve el error para mostrar, o null si salio bien.
    /// </summary>
    public async Task<string?> TrasladarAsync(int empleadoId, Pedido p)
    {
        var e = await db.Empleados.FirstOrDefaultAsync(x => x.Id == empleadoId);
        if (e == null) return "La persona no existe.";
        if (!e.Activo) return "No se puede trasladar a alguien dado de baja.";
        var destino = await db.Asignaciones.FirstOrDefaultAsync(a => a.Id == p.AsignacionId && a.Activa);
        if (destino == null) return "Elegí a dónde se traslada.";
        if (e.AsignacionId == null) return "Primero cargale la asignación en la que está ahora (Editar datos), y después trasladala.";
        if (e.AsignacionId == destino.Id) return $"Ya está en {destino.Nombre}.";
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        if (p.Desde > hoy.AddDays(60)) return "La fecha del traslado es muy lejana.";

        var abierto = await db.EmpleadoAsignaciones.Include(a => a.Asignacion).FirstOrDefaultAsync(a => a.EmpleadoId == e.Id && a.Hasta == null);
        if (abierto == null)
        {
            // Sin historial: el periodo actual vale desde siempre.
            abierto = new EmpleadoAsignacion { EmpleadoId = e.Id, AsignacionId = e.AsignacionId.Value, Desde = EmpleadoAsignacion.Siempre, CreadoEn = DateTime.UtcNow };
            db.EmpleadoAsignaciones.Add(abierto);
        }
        if (p.Desde <= abierto.Desde)
            return $"Está en {abierto.Asignacion?.Nombre ?? "su asignación actual"} desde el {abierto.Desde:dd/MM/yyyy}: el traslado tiene que ser posterior.";

        Seccion? sector = null;
        if (p.SeccionId != null)
        {
            sector = await db.Secciones.FirstOrDefaultAsync(s => s.Id == p.SeccionId && !s.EsBaja);
            if (sector == null) return "Elegí un sector válido.";
            if (sector.AsignacionId != null && sector.AsignacionId != destino.Id) return $"El sector {sector.Descripcion} no es de {destino.Nombre}.";
        }
        var horarioId = p.HorarioId ?? sector?.HorarioId;
        if (horarioId != null && !await db.Horarios.AnyAsync(h => h.Id == horarioId && h.Activo)) return "Elegí un horario válido.";

        var ahora = DateTime.UtcNow;
        var nota = string.IsNullOrWhiteSpace(p.Observacion) ? null : p.Observacion.Trim();
        abierto.Hasta = p.Desde.AddDays(-1);
        db.EmpleadoAsignaciones.Add(new EmpleadoAsignacion
        {
            EmpleadoId = e.Id, AsignacionId = destino.Id, Desde = p.Desde, Usuario = alcance.NombreUsuario, CreadoEn = ahora,
            Observacion = nota ?? "Traslado",
        });
        e.AsignacionId = destino.Id;
        if (sector != null && sector.Id != e.SeccionId) await PasarDeSectorAsync(e, sector.Id, p.Desde, ahora, nota ?? $"Traslado a {destino.Nombre}");
        if (horarioId is int h) await CambiarHorarioAsync(e.Id, h, p.Desde, ahora, nota);
        e.ActualizadoEn = ahora;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Cambio de sector desde una fecha: cierra el periodo actual el dia anterior y abre el nuevo; con cambiarHorario, pasa
    /// tambien al horario habitual del sector desde esa fecha. Devuelve el error para mostrar, o null si salio bien.
    /// </summary>
    public async Task<string?> CambiarSectorAsync(int empleadoId, int seccionId, DateOnly desde, bool cambiarHorario, string? observacion)
    {
        var e = await db.Empleados.FirstOrDefaultAsync(x => x.Id == empleadoId);
        if (e == null) return "La persona no existe.";
        if (!e.Activo) return "No se puede cambiar de sector a alguien dado de baja.";
        var sector = await db.Secciones.FirstOrDefaultAsync(s => s.Id == seccionId && !s.EsBaja);
        if (sector == null) return "Elegí el sector nuevo.";
        if (sector.Id == e.SeccionId) return $"Ya está en {sector.Descripcion}.";
        if (desde > DateOnly.FromDateTime(DateTime.Today).AddDays(60)) return "La fecha del cambio es muy lejana.";
        var abierto = await db.EmpleadoSectores.FirstOrDefaultAsync(x => x.EmpleadoId == e.Id && x.Hasta == null);
        if (abierto != null && desde <= abierto.Desde)
            return $"Está en su sector actual desde el {abierto.Desde:dd/MM/yyyy}: el cambio tiene que ser posterior. Si el sector estaba mal cargado, corregilo en \"Editar datos\".";
        if (cambiarHorario && sector.HorarioId is int hs && !await db.Horarios.AnyAsync(h => h.Id == hs && h.Activo))
            return $"El horario habitual de {sector.Descripcion} está desactivado: cambiá el sector sin el horario y asignale uno a mano.";
        var ahora = DateTime.UtcNow;
        var nota = string.IsNullOrWhiteSpace(observacion) ? null : observacion.Trim();
        await PasarDeSectorAsync(e, sector.Id, desde, ahora, nota ?? "Cambio de sector");
        if (cambiarHorario && sector.HorarioId is int h) await CambiarHorarioAsync(e.Id, h, desde, ahora, nota ?? $"Pasa a {sector.Descripcion}");
        e.ActualizadoEn = ahora;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Cierra el periodo de sector abierto el dia anterior (lo crea "desde siempre" si no habia historial) y abre el nuevo. No guarda.</summary>
    private async Task PasarDeSectorAsync(Empleado e, int seccionId, DateOnly desde, DateTime ahora, string observacion)
    {
        var abierto = await db.EmpleadoSectores.FirstOrDefaultAsync(x => x.EmpleadoId == e.Id && x.Hasta == null);
        if (abierto == null && e.SeccionId is int actual)
            db.EmpleadoSectores.Add(abierto = new EmpleadoSector { EmpleadoId = e.Id, SeccionId = actual, Desde = EmpleadoAsignacion.Siempre, CreadoEn = ahora });
        if (abierto != null && abierto.Desde >= desde) { abierto.SeccionId = seccionId; abierto.Usuario = alcance.NombreUsuario; abierto.CreadoEn = ahora; abierto.Observacion = observacion; }
        else
        {
            if (abierto != null) abierto.Hasta = desde.AddDays(-1);
            db.EmpleadoSectores.Add(new EmpleadoSector
            {
                EmpleadoId = e.Id, SeccionId = seccionId, Desde = desde, Usuario = alcance.NombreUsuario, CreadoEn = ahora, Observacion = observacion,
            });
        }
        e.SeccionId = seccionId;
        if (e.CronosIdPersona != null) e.SectorDesdeAsis = true; // Cronos ya no lo cambia
    }

    /// <summary>Correccion: el sector actual estaba mal cargado. Cambia el periodo abierto sin abrir otro. No guarda.</summary>
    public async Task CorregirSectorAsync(int empleadoId, int? seccionId)
    {
        var abierto = await db.EmpleadoSectores.FirstOrDefaultAsync(x => x.EmpleadoId == empleadoId && x.Hasta == null);
        if (abierto == null) return; // sin historial: el sector vale desde siempre
        if (seccionId is int s) { abierto.SeccionId = s; abierto.Usuario = alcance.NombreUsuario; abierto.CreadoEn = DateTime.UtcNow; abierto.Observacion = "Sector corregido"; }
        else if (abierto.Desde == EmpleadoAsignacion.Siempre) db.EmpleadoSectores.Remove(abierto);
    }

    /// <summary>Horario desde la fecha del traslado: cierra el vigente el dia anterior (si ya rige ese dia, lo reemplaza).</summary>
    private async Task CambiarHorarioAsync(int empleadoId, int horarioId, DateOnly desde, DateTime ahora, string? nota)
    {
        var vigente = await db.EmpleadoHorarios.Where(x => x.EmpleadoId == empleadoId && x.VigenteHasta == null)
            .OrderByDescending(x => x.VigenteDesde).FirstOrDefaultAsync();
        if (vigente?.HorarioId == horarioId) return;
        var obs = nota ?? "Traslado";
        if (vigente != null && vigente.VigenteDesde >= desde)
        {
            vigente.HorarioId = horarioId; vigente.Usuario = alcance.NombreUsuario; vigente.CreadoEn = ahora; vigente.Observacion = obs;
            return;
        }
        if (vigente != null) vigente.VigenteHasta = desde.AddDays(-1);
        db.EmpleadoHorarios.Add(new EmpleadoHorario
        {
            EmpleadoId = empleadoId, HorarioId = horarioId, VigenteDesde = desde, Usuario = alcance.NombreUsuario, CreadoEn = ahora, Observacion = obs,
        });
    }
}
