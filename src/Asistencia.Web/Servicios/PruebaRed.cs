using System.Net.NetworkInformation;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Web.Servicios;

/// <summary>
/// "Probar conexion" de un reloj: ping desde el servidor, en el momento. No se conecta al reloj (un A300 atiende una sola
/// conexion y cortaria una descarga o el menu abierto), asi que se puede usar siempre, aunque el reloj no se descargue desde Asis.
/// </summary>
public static class PruebaRed
{
    public static async Task<(bool Ok, string Texto)> ProbarAsync(Reloj reloj)
    {
        var tiempos = new List<long>();
        for (int i = 0; i < 4; i++)
        {
            try
            {
                using var ping = new Ping();
                var r = await ping.SendPingAsync(reloj.Ip, 2000);
                if (r.Status == IPStatus.Success) tiempos.Add(r.RoundtripTime);
            }
            catch (Exception ex) when (ex is PingException or ArgumentException) { }
        }
        return tiempos.Count > 0
            ? (true, $"Responde: {tiempos.Count} de 4 pings, {tiempos.Average():0} ms en promedio." + (tiempos.Count < 4 ? " Se pierden paquetes: el enlace del local está inestable." : ""))
            : (false, EstadoRed.SinPing(reloj)
                ? "No contesta el ping, pero la última descarga salió bien: la red del local bloquea el ping."
                : "No responde: 0 de 4 pings. Revisar en el local si el reloj está prendido y si hay conexión (VPN, router, cable).");
    }
}
