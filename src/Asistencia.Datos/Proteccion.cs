using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Asistencia.Datos;

/// <summary>
/// Cifra y descifra secretos guardados en la base (clave de cada reloj, clave del correo).
/// El panel y el conector comparten las llaves en una carpeta (Asistencia:CarpetaClaves,
/// por defecto C:\Asistencia\Claves); en Windows las llaves se protegen ademas con DPAPI del equipo.
/// </summary>
public sealed class Proteccion(IDataProtectionProvider proveedor)
{
    private readonly IDataProtector protector = proveedor.CreateProtector("Asistencia.Secretos.v1");

    public string Cifrar(string texto) => protector.Protect(texto);

    public string? Descifrar(string? cifrado)
    {
        if (string.IsNullOrEmpty(cifrado)) return null;
        try { return protector.Unprotect(cifrado); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    public static void Registrar(IServiceCollection servicios, IConfiguration config)
    {
        var carpeta = config["Asistencia:CarpetaClaves"]
            ?? (OperatingSystem.IsWindows() ? @"C:\Asistencia\Claves" : Path.Combine(AppContext.BaseDirectory, "claves"));
        Directory.CreateDirectory(carpeta);
        var dp = servicios.AddDataProtection()
            .SetApplicationName("Asistencia")
            .PersistKeysToFileSystem(new DirectoryInfo(carpeta));
        if (OperatingSystem.IsWindows()) dp.ProtectKeysWithDpapi(protectToLocalMachine: true);
        servicios.AddSingleton<Proteccion>();
    }
}
