namespace Asistencia.Web.Servicios;

/// <summary>Fotos que se suben al panel (de usuarios y de empleados): PNG, JPG o WEBP, hasta 2 MB.</summary>
public static class Fotos
{
    public const int MaxKb = 2048;
    public const string Aceptadas = "image/png,image/jpeg,image/webp";

    /// <summary>Lee la foto y mira el contenido, no solo lo que dice el navegador.</summary>
    public static async Task<(byte[]? Contenido, string? Tipo, string? Error)> LeerAsync(IFormFile? archivo)
    {
        if (archivo is not { Length: > 0 }) return (null, null, "Elegí una foto.");
        if (archivo.Length > MaxKb * 1024) return (null, null, "La foto no puede pesar más de 2 MB.");
        using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms);
        var b = ms.ToArray();
        string? tipo =
            b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? "image/png" :
            b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg" :
            b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' ? "image/webp" :
            null;
        return tipo == null ? (null, null, "La foto tiene que ser una imagen PNG, JPG o WEBP.") : (b, tipo, null);
    }
}
