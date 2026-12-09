namespace Asistencia.Web.Servicios;

/// <summary>Foto de un usuario (o de un empleado) o, si no tiene, sus iniciales. Lo dibuja Shared/_Avatar.</summary>
public sealed record Avatar(string UsuarioId, DateTime? FotoActualizada, string Nombre, string Clase = "")
{
    /// <summary>Direccion de la foto; si no se indica, la del usuario del panel.</summary>
    public string? Direccion { get; init; }
    public string Url => Direccion ?? $"/Cuenta?handler=Foto&id={Uri.EscapeDataString(UsuarioId)}&v={FotoActualizada?.Ticks}";

    /// <summary>Foto de un empleado (o sus iniciales: apellido y nombre).</summary>
    public static Avatar DeEmpleado(Asistencia.Datos.Entidades.Empleado e, string clase = "") =>
        new("", e.FotoActualizada, $"{e.Apellido}, {e.Nombre}", clase)
        {
            Direccion = $"/Empleado/{e.Id}?handler=Foto&v={e.FotoActualizada?.Ticks}",
            // Como en la ficha: inicial del apellido y del nombre.
            InicialesFijas = string.Concat(new[] { e.Apellido, e.Nombre }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()[0])).ToUpperInvariant(),
        };

    public string? InicialesFijas { get; init; }

    public string Iniciales
    {
        get
        {
            if (!string.IsNullOrEmpty(InicialesFijas)) return InicialesFijas;
            var partes = Nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return partes.Length switch
            {
                0 => "?",
                1 => partes[0][..1].ToUpperInvariant(),
                _ => (partes[0][..1] + partes[^1][..1]).ToUpperInvariant(),
            };
        }
    }
}
