using System.Security.Cryptography;
using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Reglas del acceso al menu de administrador de los A300 (RelojAcceso): que PIN se pone y que le toca hacer al conector.
/// </summary>
public static class AccesoAdmin
{
    /// <summary>Usuario administrador de los relojes de locales (el mismo que usan en CrossChex).</summary>
    public const int Administrador = 999999;
    /// <summary>Digitos del PIN que se le pasa al encargado (como hoy) y del que queda al cerrar (nadie lo dicta).</summary>
    public const int DigitosApertura = 4, DigitosCierre = 6;
    /// <summary>Duraciones que se ofrecen al abrir, en minutos.</summary>
    public static readonly int[] Duraciones = [30, 60, 120, 240, 480, 720];
    public const int DuracionPorDefecto = 60;
    /// <summary>Entre intentos fallidos (el reloj puede estar descargando o con alguien en el menu).</summary>
    public static readonly TimeSpan EsperaReintento = TimeSpan.FromMinutes(2);
    /// <summary>Intentos para abrir antes de darlo por fallido. Cerrar se reintenta siempre.</summary>
    public const int IntentosApertura = 3;

    public const string Abrir = "abrir", Cerrar = "cerrar";

    /// <summary>PIN al azar sin cero adelante, sin todos los digitos iguales y sin escaleras (1234, 4321).</summary>
    public static string NuevoPin(int digitos)
    {
        while (true)
        {
            var c = new char[digitos];
            c[0] = (char)('1' + RandomNumberGenerator.GetInt32(9));
            for (int i = 1; i < digitos; i++) c[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
            var pin = new string(c);
            if (EsPinAceptable(pin)) return pin;
        }
    }

    public static bool EsPinAceptable(string pin)
    {
        if (pin.Length < 4 || pin.Length > 6 || pin[0] == '0' || !pin.All(char.IsAsciiDigit)) return false;
        if (pin.Distinct().Count() == 1) return false;
        bool sube = true, baja = true;
        for (int i = 1; i < pin.Length; i++)
        {
            if (pin[i] != pin[i - 1] + 1) sube = false;
            if (pin[i] != pin[i - 1] - 1) baja = false;
        }
        return !sube && !baja;
    }

    /// <summary>Que le toca al conector con este acceso ahora: Abrir, Cerrar o null (nada).</summary>
    public static string? Tarea(RelojAcceso a, DateTime ahora)
    {
        bool espero = a.IntentoEn is DateTime i && ahora - i < EsperaReintento;
        return a.Estado switch
        {
            EstadoAcceso.Abriendo when !espero => Abrir,
            EstadoAcceso.Abierto when ahora >= a.VenceEn => Cerrar,
            EstadoAcceso.Cerrando when !espero => Cerrar,
            _ => null,
        };
    }

    /// <summary>Texto del estado para la pantalla.</summary>
    public static string Texto(string estado) => estado switch
    {
        EstadoAcceso.Abriendo => "Abriendo…",
        EstadoAcceso.Abierto => "Abierto",
        EstadoAcceso.Cerrando => "Cerrando…",
        EstadoAcceso.Cerrado => "Cerrado",
        EstadoAcceso.NoAbrio => "No se pudo abrir",
        EstadoAcceso.Cancelado => "Cancelado",
        _ => estado,
    };
}
