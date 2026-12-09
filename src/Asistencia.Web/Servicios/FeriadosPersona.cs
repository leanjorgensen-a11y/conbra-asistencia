using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// El feriado de cada persona en cada dia: los generales, los de su sector (Feriado.Secciones) y los compensados por
/// persona (FeriadoCompensado: el feriado se trabaja como dia comun y el dia que se toma a cambio es su feriado).
/// </summary>
public sealed class FeriadosPersona(AsistenciaContext db)
{
    public sealed class Mapa(Dictionary<DateOnly, Feriado> generales, Dictionary<(int Empleado, DateOnly Fecha), Feriado?> propios)
    {
        public static readonly Mapa Vacio = new([], []);

        /// <summary>Feriado de la persona ese dia (null si para ella es un dia comun).</summary>
        public Feriado? De(Empleado e, DateOnly fecha) =>
            propios.TryGetValue((e.Id, fecha), out var propio) ? propio
            : generales.TryGetValue(fecha, out var f) && f.AplicaA(e.SeccionId) ? f : null;
    }

    public async Task<Mapa> CargarAsync(IReadOnlyCollection<int> empleados, DateOnly desde, DateOnly hasta)
    {
        var compensados = await db.FeriadosCompensados.AsNoTracking()
            .Where(c => empleados.Contains(c.EmpleadoId) && (c.Fecha >= desde && c.Fecha <= hasta || c.Compensa >= desde && c.Compensa <= hasta))
            .ToListAsync();
        var fechas = compensados.Select(c => c.Fecha).ToList();
        var generales = await db.Feriados.AsNoTracking()
            .Where(f => f.Activo && (f.Fecha >= desde && f.Fecha <= hasta || fechas.Contains(f.Fecha)))
            .ToDictionaryAsync(f => f.Fecha);
        var propios = new Dictionary<(int, DateOnly), Feriado?>();
        foreach (var c in compensados)
        {
            generales.TryGetValue(c.Fecha, out var original);
            propios[(c.EmpleadoId, c.Fecha)] = null; // el feriado se trabajo como un dia comun
            propios[(c.EmpleadoId, c.Compensa)] = new Feriado
            {
                Fecha = c.Compensa,
                Descripcion = $"Compensa el feriado del {c.Fecha:dd/MM}" + (original != null ? $" ({original.Descripcion})" : ""),
                PagaFeriado = original?.PagaFeriado ?? true, PagaNormales = original?.PagaNormales ?? false,
            };
        }
        return new Mapa(generales, propios);
    }
}
