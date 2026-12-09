using Microsoft.AspNetCore.Identity;

namespace Asistencia.Datos.Entidades;

/// <summary>Usuario del panel web.</summary>
public class Usuario : IdentityUser
{
    public required string NombreCompleto { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime CreadoEn { get; set; }
    public DateTime? UltimoIngreso { get; set; }
    /// <summary>Cuando cambio la foto por ultima vez (null = sin foto). Sirve tambien para no usar la vieja del cache.</summary>
    public DateTime? FotoActualizada { get; set; }
    public DateTime? ClaveCambiadaEn { get; set; }
    /// <summary>Tamaño de la pantalla que eligio el usuario: "normal" = 100 %; null o "compacto" = todo al 75 % (el de fabrica, pedido el 20/10/2026).</summary>
    public string? Tamano { get; set; }
    public List<Seccion> Secciones { get; set; } = [];
    /// <summary>RRHH: las asignaciones (Central, Sucursales...) que puede ver y modificar. Vacia = todas.</summary>
    public List<Asignacion> Asignaciones { get; set; } = [];
}

/// <summary>Foto del usuario, aparte para no traerla cada vez que se lee el usuario.</summary>
public class UsuarioFoto
{
    public required string UsuarioId { get; set; }
    public required byte[] Contenido { get; set; }
    public required string Tipo { get; set; }
}

public static class TamanoPantalla
{
    public const string Compacto = "compacto";
    public const string Normal = "normal";
    /// <summary>Compacto salvo que el usuario haya elegido el normal.</summary>
    public static bool EsCompacto(string? tamano) => tamano != Normal;
}

/// <summary>Perfiles del panel. Un usuario tiene uno.</summary>
public static class Perfiles
{
    /// <summary>Todo, incluida la configuracion y los usuarios.</summary>
    public const string Administrador = "Administrador";
    /// <summary>Todos los empleados de sus asignaciones (o de todas, si no tiene marcadas): corrige fichadas, carga novedades, saca informes.</summary>
    public const string Rrhh = "RRHH";
    /// <summary>Solo las secciones asignadas: ve y carga novedades.</summary>
    public const string Encargado = "Encargado";
    /// <summary>Solo lectura de las secciones asignadas.</summary>
    public const string Consulta = "Consulta";
    /// <summary>Solo Gestion de relojes: el tablero (arriba o caidos), abrir el menu de los relojes para enrolar y la lista de relojes. No ve empleados.</summary>
    public const string Enrolador = "Enrolador";

    public static readonly string[] Todos = [Administrador, Rrhh, Encargado, Consulta, Enrolador];

    /// <summary>Paginas que puede abrir un Enrolador (el resto lo manda al tablero de relojes).</summary>
    public static bool PaginaDeEnrolador(string pagina) =>
        pagina.StartsWith("/Gestion") || pagina is "/Configuracion/Relojes" or "/Enrolamiento" || pagina.StartsWith("/Cuenta")
        || pagina is "/Salir" or "/Ingresar" or "/SinPermiso" or "/Error" or "/Marca";

    /// <summary>Perfiles que ven a todos los empleados, sin restriccion de seccion.</summary>
    public static bool VeTodo(string perfil) => perfil is Administrador or Rrhh;
}
