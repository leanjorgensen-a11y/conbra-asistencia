using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Si un reloj esta arriba o caido, segun el ping que le hace el Conector cada minuto. Se usa ping y no una conexion al
/// reloj: los A300 atienden una sola conexion y una de prueba cortaria una descarga o el menu abierto. Ping dice si la red
/// llega (VPN, cable, reloj prendido); si el reloj responde pero no descarga, lo dice la ultima descarga.
/// Para no marcar caido un enlace con perdida de paquetes (Salta), cada ciclo manda varios pings y el reloj se da por caido
/// recien despues de <see cref="CiclosParaCaido"/> ciclos seguidos sin ninguna respuesta.
/// </summary>
public static class EstadoRed
{
    public static readonly TimeSpan Ciclo = TimeSpan.FromMinutes(1);
    public const int PingsPorCiclo = 3;
    public const int EsperaPingMs = 1500;
    public const int CiclosParaCaido = 2;

    /// <summary>Lo que sigue al ping de este ciclo. El cambio de estado lo hace <see cref="Aplicar"/>.</summary>
    public sealed record Seguimiento(int Fallas, DateTime? PrimeraFalla);

    /// <summary>
    /// Aplica el resultado de un ciclo al reloj. Devuelve el seguimiento para el proximo ciclo y, si cambio el estado, la caida
    /// que empieza (nueva) o la que termina (hay que ponerle Hasta).
    /// </summary>
    public static (Seguimiento Siguiente, bool Cayo, bool Volvio, DateTime? CaidaDesde) Aplicar(Reloj r, Seguimiento previo, bool respondio, int? ms, DateTime ahora)
    {
        r.PingEn = ahora;
        if (respondio)
        {
            r.PingMs = ms;
            bool volvio = r.Responde == false;
            if (r.Responde != true) { r.Responde = true; r.RespondeDesde = ahora; }
            return (new Seguimiento(0, null), false, volvio, null);
        }
        var siguiente = new Seguimiento(previo.Fallas + 1, previo.PrimeraFalla ?? ahora);
        if (siguiente.Fallas >= CiclosParaCaido && r.Responde != false)
        {
            r.Responde = false;
            r.RespondeDesde = siguiente.PrimeraFalla;
            return (siguiente, true, false, siguiente.PrimeraFalla);
        }
        return (siguiente, false, false, null);
    }

    /// <summary>Como se ve en el tablero: Caido, Problema (responde pero no descarga), Funciona, SinMedir o Inactivo.</summary>
    public static string Clasificar(Reloj r, DateTime ahora, int horasSinDatos)
    {
        if (!r.Activo) return Inactivo;
        // Si descargo bien despues de "caerse", el reloj anda: el local bloquea el ping.
        if (r.Responde == false && SinPing(r)) return Funciona;
        if (r.Responde == false) return Caido;
        if (r.Responde == null) return SinMedir;
        if (r.DescargaDirecta && r.UltimaDescargaEn is DateTime d && !r.UltimaDescargaOk) return Problema;
        if (r.DescargaDirecta && r.UltimaDescargaEn is DateTime u && ahora - u > TimeSpan.FromHours(Math.Max(1, horasSinDatos))) return Problema;
        return Funciona;
    }

    /// <summary>No contesta el ping pero descargo bien despues de que se dejo de contestar: la red del local bloquea el ping.</summary>
    public static bool SinPing(Reloj r) =>
        r.Responde == false && r.DescargaDirecta && r.UltimaDescargaOk && r.UltimaDescargaEn is DateTime u && r.RespondeDesde is DateTime d && u > d;

    public const string Funciona = "Funciona", Problema = "Problema", Caido = "Caido", SinMedir = "SinMedir", Inactivo = "Inactivo";

    /// <summary>Minutos caido dentro del periodo, sumando las caidas (las abiertas, hasta ahora).</summary>
    public static double MinutosCaido(IEnumerable<RelojCaida> caidas, DateTime desde, DateTime hasta) =>
        caidas.Sum(c =>
        {
            var ini = c.Desde < desde ? desde : c.Desde;
            var fin = (c.Hasta ?? hasta) > hasta ? hasta : c.Hasta ?? hasta;
            return fin > ini ? (fin - ini).TotalMinutes : 0;
        });

    /// <summary>"3 d 4 h", "2 h 15 min", "40 min".</summary>
    public static string Duracion(TimeSpan t) =>
        t.TotalDays >= 1 ? $"{(int)t.TotalDays} d {t.Hours} h" : t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, (int)t.TotalMinutes)} min";
}
