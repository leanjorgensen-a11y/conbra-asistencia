using System.Buffers.Binary;
using System.Globalization;

namespace Asistencia.Datos.Carga;

/// <summary>
/// Plantillas biometricas como las guarda Cronos: los valores enteros de la plantilla del SDK del reloj, cada uno terminado
/// en '+' ("12+-3+0+"). En Asis se guardan como int32 little-endian, que es lo que se le vuelve a pasar al SDK.
/// </summary>
public static class PlantillaTexto
{
    /// <summary>Los valores del texto de Cronos, o null si algun valor no es un entero valido.</summary>
    public static int[]? Valores(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var partes = texto.Trim().Split('+', StringSplitOptions.RemoveEmptyEntries);
        var valores = new int[partes.Length];
        for (int i = 0; i < partes.Length; i++)
            if (!int.TryParse(partes[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out valores[i])) return null;
        return valores.Length == 0 ? null : valores;
    }

    public static byte[] ABytes(int[] valores)
    {
        var bytes = new byte[valores.Length * 4];
        for (int i = 0; i < valores.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4), valores[i]);
        return bytes;
    }

    public static int[] AValores(byte[] bytes)
    {
        var valores = new int[bytes.Length / 4];
        for (int i = 0; i < valores.Length; i++) valores[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(i * 4));
        return valores;
    }
}
