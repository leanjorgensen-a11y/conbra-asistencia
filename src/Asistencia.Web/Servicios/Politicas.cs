namespace Asistencia.Web.Servicios;

public static class Politicas
{
    public const string Administrar = "Administrar";
    public const string CorregirFichadas = "CorregirFichadas";
    public const string CargarNovedades = "CargarNovedades";
    /// <summary>Abrir y cerrar el menu de administrador de los relojes (Gestion de relojes): administradores y enroladores.</summary>
    public const string GestionarRelojes = "GestionarRelojes";
    /// <summary>Estado del sistema (anomalias, respaldos, cortes): solo administradores.</summary>
    public const string VerSistema = "VerSistema";
    /// <summary>Lista de relojes (Configuracion > Relojes, solo lectura): administradores, RRHH y enroladores.</summary>
    public const string VerRelojes = "VerRelojes";
    /// <summary>Orden de enrolamiento de una persona (Enrolamiento): administradores, RRHH y enroladores.</summary>
    public const string Enrolar = "Enrolar";
}
