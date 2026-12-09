using Microsoft.EntityFrameworkCore;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Que pedirle a un reloj para que tenga solo lo que dice Asis (regla acordada el 19/10/2026):
/// - Se inhabilitan todas las credenciales de quien sigue enrolado y esta de baja (si el bloqueo por baja esta activado),
///   tiene un bloqueo o una suspension vigente, o es un numero que no es de nadie en Asis.
/// - Se vuelven a habilitar las de quien estaba bloqueado y ya no tiene motivo (se reactivo, termino su bloqueo, o se dio
///   de alta en Asis con ese numero).
/// - A los <see cref="DiasHastaBorrar"/> dias se borran del reloj: las bajas (contando desde la fecha de baja) y los
///   numeros desconocidos (desde que se inhabilitaron).
/// Nunca se tocan el 1, el 6666 ni los usuarios con privilegio de administrador en el reloj.
/// </summary>
public static class PlanBloqueos
{
    public const int DiasHastaBorrar = 90;
    /// <summary>Administradores del reloj que no son personas de Asis.</summary>
    public static readonly IReadOnlySet<int> Protegidos = new HashSet<int> { 1, 6666 };

    /// <summary>Que el conector revise los bloqueos de todos los relojes en el proximo minuto (cambio una sancion o un bloqueo).</summary>
    public static Task RevisarYaAsync(AsistenciaContext db) =>
        db.Relojes.Where(r => r.BloqueosEn != null).ExecuteUpdateAsync(s => s.SetProperty(r => r.BloqueosEn, (DateTime?)null));

    public sealed record Pedido(int NumeroReloj, bool Habilitar);

    /// <param name="enrolados">Numeros que el reloj tiene enrolados (ultima lectura de su lista).</param>
    /// <param name="bajas">Numeros de las personas dadas de baja en Asis (vacio si el bloqueo por baja esta desactivado).</param>
    /// <param name="sancionados">Numeros de las personas con un bloqueo o una suspension vigente.</param>
    /// <param name="activos">Numeros de las personas activas en Asis.</param>
    /// <param name="bloqueados">Numeros ya bloqueados en este reloj (RelojBloqueo).</param>
    /// <param name="desconocidos">Numeros enrolados que no son de nadie en Asis, sin los protegidos ni los administradores.</param>
    public static List<Pedido> Calcular(IReadOnlySet<int> enrolados, IReadOnlySet<int> bajas, IReadOnlySet<int> sancionados,
        IReadOnlySet<int> activos, IReadOnlySet<int> bloqueados, IReadOnlySet<int>? desconocidos = null)
    {
        var pedidos = new List<Pedido>();
        var bloquear = bajas.Union(sancionados).Union(desconocidos ?? new HashSet<int>()).Where(n => !Protegidos.Contains(n));
        foreach (var n in bloquear.Where(n => enrolados.Contains(n) && !bloqueados.Contains(n)).Order())
            pedidos.Add(new(n, Habilitar: false));
        // Una baja bloqueada no se habilita aunque se desactive el bloqueo por baja: solo al reactivarse.
        foreach (var n in bloqueados.Where(n => activos.Contains(n) && !bajas.Contains(n) && !sancionados.Contains(n)).Order())
            pedidos.Add(new(n, Habilitar: true));
        return pedidos;
    }

    public sealed record Bloqueado(int NumeroReloj, DateTime BloqueadoEn);

    /// <summary>Cuando se borra del reloj un numero bloqueado (null = no se borra: esta activo, o es una baja con el bloqueo por baja desactivado).</summary>
    /// <param name="fechaBaja">Si es una baja de Asis: su fecha de baja (o null si no la tiene). Null y no es baja = desconocido.</param>
    public static DateOnly? SeBorraEl(Bloqueado b, bool esBaja, DateOnly? fechaBaja, bool esDesconocido, bool porBaja)
    {
        if (Protegidos.Contains(b.NumeroReloj)) return null;
        var bloqueado = DateOnly.FromDateTime(b.BloqueadoEn);
        if (esDesconocido) return bloqueado.AddDays(DiasHastaBorrar);
        if (esBaja && porBaja)
        {
            var desde = fechaBaja ?? bloqueado;
            var fecha = desde.AddDays(DiasHastaBorrar);
            // Siempre al menos un dia despues de inhabilitarla: queda un margen para ver que no fichaba nadie con eso.
            return fecha > bloqueado ? fecha : bloqueado.AddDays(1);
        }
        return null;
    }
}
