using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>Parametros de los avisos (Contratos > Ajustes).</summary>
public sealed record ReglasContratos(int AvisoDias = 25, int AvisoPlazoFijoDias = 25, int EvaluacionDias = 90, int PruebaDias = 180, bool EvaluarIndeterminados = false);

/// <summary>Grupo para las solapas: decidir, vigente, sinvenc (sin vencimiento) o fin (terminado).</summary>
public sealed record EstadoContrato(string Clave, string Texto, string Tono, string Grupo, int? Dias);

/// <summary>Consulta al encargado o evaluacion: hecha, pendiente (ya toca) o futura.</summary>
public sealed record TareaContrato(string Clave, string Texto, DateOnly? Fecha);

/// <summary>
/// Reglas de vencimientos de contratos (las de la planilla que armo RRHH): fin del periodo de prueba, aviso antes
/// de vencer, consulta al encargado y evaluacion de desempeño.
/// </summary>
public static class CalculoContratos
{
    static string Dias(int n) => n == 1 ? "1 día" : $"{n} días";

    public static int AvisoDe(Contrato c, ReglasContratos r) => c.Modalidad == ModalidadContrato.PlazoFijo ? r.AvisoPlazoFijoDias : r.AvisoDias;

    /// <summary>Vencimiento: el cargado, o en periodo de prueba el inicio mas los dias configurados.</summary>
    public static DateOnly? Fin(Contrato c, ReglasContratos r) =>
        c.Modalidad == ModalidadContrato.Indeterminado ? null
        : c.Fin ?? (c.Modalidad == ModalidadContrato.Prueba ? c.Inicio.AddDays(r.PruebaDias) : null);

    /// <param name="pase">Indeterminado abierto al decidir que continua un contrato anterior: se muestra igual que esa decision.</param>
    public static EstadoContrato Estado(Contrato c, ReglasContratos r, DateOnly hoy, bool pase = false)
    {
        if (c.Decision != null && DecisionContrato.Bajas.TryGetValue(c.Decision, out var baja)) return new("baja", baja, "info", "fin", 0);
        if (c.Decision == DecisionContrato.Continua || c.Modalidad == ModalidadContrato.Indeterminado && pase)
            return new("continua", "Continúa por tiempo indeterminado", "ok", "sinvenc", null);
        if (c.Modalidad == ModalidadContrato.Indeterminado) return new("sinvenc", "Sin vencimiento", "info", "sinvenc", null);
        var fin = Fin(c, r);
        if (fin == null && c.Decision == DecisionContrato.Vence) return new("finaliza", "Se deja vencer", "info", "fin", 0);
        if (fin == null) return new("sinfecha", "Falta la fecha de fin", "atencion", "decidir", null);
        int dias = fin.Value.DayNumber - hoy.DayNumber;
        if (c.Decision == DecisionContrato.Vence)
            return dias < 0 ? new("finalizado", "Finalizado", "info", "fin", dias) : new("finaliza", "Se deja vencer", "info", "fin", dias);
        if (dias < 0) return new("vencido", $"Venció hace {Dias(-dias)}, sin decisión", "problema", "decidir", dias);
        if (dias <= AvisoDe(c, r)) return new("decidir", dias == 0 ? "Vence hoy" : $"Vence en {Dias(dias)}", "atencion", "decidir", dias);
        return new("vigente", $"Vigente, faltan {Dias(dias)}", "ok", "vigente", dias);
    }

    public static TareaContrato? Evaluacion(Contrato c, EstadoContrato e, ReglasContratos r, DateOnly hoy)
    {
        if (c.Modalidad == ModalidadContrato.Indeterminado && !r.EvaluarIndeterminados) return null;
        if (c.Evaluado) return new("hecha", "Evaluada", null);
        if (e.Clave is "finalizado" or "baja") return null;
        var fecha = c.Inicio.AddDays(r.EvaluacionDias);
        if (c.EvaluacionConsultada && fecha <= hoy) return new("pendiente", "Pedida al encargado, falta evaluar", fecha);
        return fecha <= hoy ? new("pendiente", $"Pendiente desde el {fecha:dd/MM/yyyy}", fecha) : new("futura", $"El {fecha:dd/MM/yyyy}", fecha);
    }

    public static TareaContrato? Consulta(Contrato c, EstadoContrato e, ReglasContratos r, DateOnly hoy)
    {
        if (c.Modalidad == ModalidadContrato.Indeterminado) return null;
        if (c.Consultado) return new("hecha", "Consultado", null);
        if (e.Grupo == "fin" || e.Clave == "continua") return null;
        if (Fin(c, r) is not DateOnly fin) return null;
        var fecha = fin.AddDays(-AvisoDe(c, r));
        return fecha <= hoy ? new("pendiente", $"Pendiente desde el {fecha:dd/MM/yyyy}", fecha) : new("futura", $"El {fecha:dd/MM/yyyy}", fecha);
    }

    /// <summary>"Hoy": lo que hay que hacer (decidir, o una evaluacion o consulta que ya toca).</summary>
    public static bool Pendiente(Contrato c, ReglasContratos r, DateOnly hoy)
    {
        var e = Estado(c, r, hoy);
        return e.Grupo == "decidir" || Evaluacion(c, e, r, hoy)?.Clave == "pendiente" || Consulta(c, e, r, hoy)?.Clave == "pendiente";
    }
}
