using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Copia de las credenciales entre los relojes y Asis (probado el 20/10/2026: la cara leida en un reloj y escrita en otro
/// reconoce a la persona):
/// - Copia de seguridad: lo que una persona activa tiene en un reloj (cara, huellas, tarjeta, clave) y Asis no tiene, se
///   lee del reloj y se guarda en Asis. Asi, si un reloj se rompe o lo cambian, se puede volver a cargar entero.
/// - Enrolamiento: a quien se le agrega un reloj en su orden de enrolamiento se le escribe ahi lo que Asis tiene de el.
/// - Restauracion: a un reloj borrado o reemplazado se le escribe lo que tenia cada persona activa (su ultima lista buena).
/// Nunca se tocan el 1, el 6666 ni los administradores del reloj, y nunca se pisa algo que el reloj ya tiene.
/// </summary>
public static class PlanCopias
{
    /// <summary>Respaldos del HF19N que se copian: 0-9 huellas, 11 tarjeta, 15 clave, 17 cara (50 y 51 no hacen falta).</summary>
    public const int Tarjeta = 11, Clave = 15, Cara = 17;

    /// <summary>Tipo e indice de la plantilla de Asis para un respaldo del reloj (null si ese respaldo no se copia).</summary>
    public static (string Tipo, int Indice)? Plantilla(int respaldo) => respaldo switch
    {
        >= 0 and <= 9 => (TipoPlantilla.Huella, respaldo),
        Tarjeta => (TipoPlantilla.Tarjeta, 0),
        10 or Clave => (TipoPlantilla.Clave, 0),
        Cara => (TipoPlantilla.Cara, 0),
        _ => null,
    };

    /// <summary>Respaldo del reloj donde va una plantilla de Asis (null si no corresponde).</summary>
    public static int? Respaldo(string tipo, int indice) => tipo switch
    {
        TipoPlantilla.Huella when indice is >= 0 and <= 9 => indice,
        TipoPlantilla.Tarjeta => Tarjeta,
        TipoPlantilla.Clave => Clave,
        TipoPlantilla.Cara => Cara,
        _ => null,
    };

    public static string Nombre(int respaldo) => respaldo switch
    {
        Cara => "cara",
        Tarjeta => "tarjeta",
        10 or Clave => "clave",
        >= 0 and <= 9 => $"huella {respaldo}",
        _ => $"respaldo {respaldo}",
    };

    public static IReadOnlySet<int> Respaldos(string? texto) =>
        (texto ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var n) ? n : -1).Where(n => n >= 0).ToHashSet();

    /// <summary>Persona enrolada en un reloj segun su ultima lista.</summary>
    public sealed record Enrolado(int NumeroReloj, IReadOnlySet<int> Respaldos, bool Administrador);

    /// <summary>Lo que Asis tiene de cada persona: empleadoId -> respaldos del reloj que se pueden escribir.</summary>
    public sealed record Pedido(int EmpleadoId, int NumeroReloj, int Respaldo);

    private static bool Protegido(Enrolado e) => e.Administrador || PlanBloqueos.Protegidos.Contains(e.NumeroReloj);

    /// <summary>
    /// Copia de seguridad: que leer de un reloj. Lo que tiene cada persona activa y Asis no tiene.
    /// Una tarjeta que Asis tiene (aunque sea otra, o quitada desde Asis) no se vuelve a leer: la tarjeta la maneja Asis.
    /// </summary>
    /// <param name="activos">Numero de reloj -> empleadoId de las personas activas.</param>
    /// <param name="enAsis">empleadoId -> respaldos que Asis ya tiene guardados (para la tarjeta, aunque este vacia).</param>
    public static List<Pedido> Faltantes(IEnumerable<Enrolado> enrolados, IReadOnlyDictionary<int, int> activos,
        IReadOnlyDictionary<int, IReadOnlySet<int>> enAsis)
    {
        var pedidos = new List<Pedido>();
        foreach (var e in enrolados.Where(e => !Protegido(e)).OrderBy(e => e.NumeroReloj))
        {
            if (!activos.TryGetValue(e.NumeroReloj, out var id)) continue;
            var tiene = enAsis.GetValueOrDefault(id) ?? new HashSet<int>();
            foreach (var r in e.Respaldos.Where(r => Plantilla(r) != null).Order())
            {
                int destino = r == 10 ? Clave : r;
                if (!tiene.Contains(destino)) pedidos.Add(new(id, e.NumeroReloj, r));
            }
        }
        // La clave puede estar en 10 y en 15: se lee una sola vez.
        return pedidos.GroupBy(p => (p.EmpleadoId, Tipo: Plantilla(p.Respaldo)!.Value)).Select(g => g.First()).ToList();
    }

    /// <summary>
    /// Enrolamiento: que escribir en un reloj de la orden de una persona. Lo que Asis tiene de ella y el reloj no, salvo lo
    /// que ya se pidio antes (hecho o pendiente).
    /// </summary>
    /// <param name="enReloj">Respaldos que la persona ya tiene en ese reloj (vacio si no esta).</param>
    /// <param name="enAsis">Respaldos que Asis puede escribir de esa persona (con datos).</param>
    /// <param name="yaPedidos">Respaldos ya pedidos para esa persona en ese reloj.</param>
    public static List<int> AEscribir(int numeroReloj, IReadOnlySet<int> enReloj, IReadOnlySet<int> enAsis, IReadOnlySet<int> yaPedidos, bool administrador)
    {
        if (administrador || PlanBloqueos.Protegidos.Contains(numeroReloj)) return [];
        bool tieneClave = enReloj.Contains(10) || enReloj.Contains(Clave);
        return enAsis.Where(r => !enReloj.Contains(r) && !yaPedidos.Contains(r) && !(r == Clave && tieneClave)).Order().ToList();
    }

    /// <summary>
    /// Restauracion: que escribir en un reloj borrado o reemplazado, segun su ultima lista buena. A cada persona activa se le
    /// escribe lo que tenia y Asis tiene; las bajas y los numeros que no son de nadie no se restauran.
    /// </summary>
    /// <returns>Los pedidos y, aparte, las personas activas a las que les falta algo en Asis (hay que enrolarlas en el reloj).</returns>
    public static (List<Pedido> Pedidos, List<(int EmpleadoId, int NumeroReloj, List<int> SinCopia)> Faltan) Restaurar(
        IEnumerable<Enrolado> ultimaLista, IReadOnlyDictionary<int, int> activos, IReadOnlyDictionary<int, IReadOnlySet<int>> enAsis)
    {
        var pedidos = new List<Pedido>();
        var faltan = new List<(int, int, List<int>)>();
        foreach (var e in ultimaLista.Where(e => !Protegido(e)).OrderBy(e => e.NumeroReloj))
        {
            if (!activos.TryGetValue(e.NumeroReloj, out var id)) continue;
            var tiene = enAsis.GetValueOrDefault(id) ?? new HashSet<int>();
            var sinCopia = new List<int>();
            foreach (var r in e.Respaldos.Where(r => Plantilla(r) != null).Select(r => r == 10 ? Clave : r).Distinct().Order())
                if (tiene.Contains(r)) pedidos.Add(new(id, e.NumeroReloj, r));
                else sinCopia.Add(r);
            if (sinCopia.Count > 0) faltan.Add((id, e.NumeroReloj, sinCopia));
        }
        return (pedidos, faltan);
    }

    /// <summary>
    /// La lista nueva de un reloj vino casi vacia comparada con la anterior: probablemente lo borraron o lo cambiaron. No se
    /// guarda, para no perder quien estaba (es lo que se usa para restaurarlo).
    /// </summary>
    public static bool ListaSospechosa(int anterior, int nueva) => anterior >= 20 && nueva * 2 < anterior;
}
