using Asistencia.Datos.Entidades;

namespace Asistencia.Web.Servicios;

/// <summary>Comprobantes de novedades (certificados): fotos o PDF, hasta 8 MB, guardados en la base (entran en el respaldo).</summary>
public static class Comprobantes
{
    public const int MaximoBytes = 8 * 1024 * 1024;
    public const string Aceptados = "image/*,application/pdf";

    /// <summary>El adjunto listo para guardar, o el motivo por el que no se acepta.</summary>
    public static async Task<(NovedadAdjunto? Adjunto, string? Error)> LeerAsync(IFormFile? archivo, string usuario)
    {
        if (archivo is not { Length: > 0 }) return (null, null);
        var tipo = archivo.ContentType?.ToLowerInvariant() ?? "";
        if (!(tipo.StartsWith("image/") || tipo == "application/pdf"))
            return (null, "El comprobante tiene que ser una foto o un PDF.");
        if (archivo.Length > MaximoBytes) return (null, "El comprobante no puede pesar más de 8 MB.");
        using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms);
        var nombre = Path.GetFileName(archivo.FileName);
        if (nombre.Length > 200) nombre = nombre[^200..];
        return (new NovedadAdjunto
        {
            Nombre = string.IsNullOrWhiteSpace(nombre) ? "comprobante" : nombre, TipoContenido = tipo, Contenido = ms.ToArray(),
            Tamano = (int)ms.Length, SubidoPor = usuario, SubidoEn = DateTime.UtcNow,
        }, null);
    }
}
