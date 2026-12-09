using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>Contrato vigente de una persona con su estado, la consulta al encargado y la evaluacion.</summary>
public sealed record FilaContrato(Empleado Empleado, Contrato Contrato, DateOnly? Fin, EstadoContrato Estado, TareaContrato? Consulta, TareaContrato? Evaluacion, bool Pendiente);

/// <summary>
/// Vencimientos de contratos (CCT 130/75), compartido por todo RRHH: la planilla que armo RRHH, pero sobre el padron
/// de Asis (legajo, ingreso real, sector) y conectado: la decision da la baja o pasa el contrato a indeterminado.
/// </summary>
public sealed class Contratos(AsistenciaContext db, Alcance alcance, Bajas bajas, ConfiguracionSistema configuracion)
{
    public async Task<ReglasContratos> ReglasAsync() => (await configuracion.ObtenerAsync()).ReglasContratos;

    /// <summary>El contrato vigente (el ultimo) de cada persona visible: activos, y los que terminaron hace menos de un año.</summary>
    /// <param name="todasLasAsignaciones">Sin el filtro global (Central, Sucursales...): solo los permisos del usuario.</param>
    public async Task<List<FilaContrato>> ListarAsync(DateOnly hoy, bool todasLasAsignaciones = false)
    {
        var r = await ReglasAsync();
        var empleados = await (todasLasAsignaciones ? await alcance.PermitidosAsync() : await alcance.EmpleadosAsync()).Include(e => e.Seccion).ToListAsync();
        var ids = empleados.Select(e => e.Id).ToList();
        var contratos = await db.Contratos.AsNoTracking().Where(c => ids.Contains(c.EmpleadoId)).ToListAsync();
        var porId = empleados.ToDictionary(e => e.Id);
        return contratos.GroupBy(c => c.EmpleadoId)
            .Select(g => (Ultimo: g.OrderBy(c => c.Inicio).ThenBy(c => c.Id).Last(), Pase: g.Any(c => c.Decision == DecisionContrato.Continua)))
            .Select(x => Fila(porId[x.Ultimo.EmpleadoId], x.Ultimo, r, hoy, x.Pase))
            .Where(f => f.Empleado.Activo || f.Contrato.DecisionFecha >= hoy.AddYears(-1) || f.Empleado.FechaBaja >= hoy.AddYears(-1))
            .ToList();
    }

    public static FilaContrato Fila(Empleado e, Contrato c, ReglasContratos r, DateOnly hoy, bool pase = false)
    {
        var estado = CalculoContratos.Estado(c, r, hoy, pase);
        return new(e, c, CalculoContratos.Fin(c, r), estado, CalculoContratos.Consulta(c, estado, r, hoy),
            CalculoContratos.Evaluacion(c, estado, r, hoy), CalculoContratos.Pendiente(c, r, hoy));
    }

    public async Task<List<Contrato>> HistorialAsync(int empleadoId) =>
        await db.Contratos.AsNoTracking().Where(c => c.EmpleadoId == empleadoId).OrderByDescending(c => c.Inicio).ThenByDescending(c => c.Id).ToListAsync();

    public static string? Validar(string modalidad, DateOnly inicio, DateOnly? fin)
    {
        if (!ModalidadContrato.Nombres.ContainsKey(modalidad)) return "Elegí la modalidad del contrato.";
        if (fin != null && fin < inicio) return "La fecha de fin no puede ser anterior al inicio.";
        if (modalidad is ModalidadContrato.PlazoFijo or ModalidadContrato.Eventual && fin == null) return "En plazo fijo y eventual hay que cargar la fecha de fin.";
        return null;
    }

    public async Task<string?> CrearAsync(int empleadoId, string modalidad, DateOnly inicio, DateOnly? fin, string? motivo, string? notas)
    {
        if (Validar(modalidad, inicio, fin) is string error) return error;
        db.Contratos.Add(new Contrato
        {
            EmpleadoId = empleadoId, Modalidad = modalidad, Inicio = inicio, Fin = modalidad == ModalidadContrato.Indeterminado ? null : fin,
            MotivoEventual = modalidad == ModalidadContrato.Eventual ? Limpio(motivo) : null, Notas = Limpio(notas),
            CreadoPor = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return null;
    }

    public async Task<string?> EditarAsync(Contrato c, string modalidad, DateOnly inicio, DateOnly? fin, string? motivo, string? notas)
    {
        if (Validar(modalidad, inicio, fin) is string error) return error;
        c.Modalidad = modalidad; c.Inicio = inicio; c.Fin = modalidad == ModalidadContrato.Indeterminado ? null : fin;
        c.MotivoEventual = modalidad == ModalidadContrato.Eventual ? Limpio(motivo) : null; c.Notas = Limpio(notas);
        c.ModificadoPor = alcance.NombreUsuario; c.ModificadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return null;
    }

    public async Task MarcarAsync(Contrato c, string que, bool valor)
    {
        if (que == "consulta") { c.Consultado = valor; c.ConsultadoPor = valor ? alcance.NombreUsuario : null; c.ConsultadoEn = valor ? DateTime.UtcNow : null; }
        else if (que == "pedida") c.EvaluacionConsultada = valor;
        else { c.Evaluado = valor; c.EvaluadoPor = valor ? alcance.NombreUsuario : null; c.EvaluadoEn = valor ? DateTime.UtcNow : null; }
        c.ModificadoPor = alcance.NombreUsuario; c.ModificadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Registra la decision al vencimiento. Continua: se abre un contrato por tiempo indeterminado desde el dia siguiente al
    /// fin. Renuncia, despido, fin anticipado u otras: se da la baja en Asis con esa fecha y ese motivo. Se deja vencer:
    /// queda anotado (la baja se da cuando pase la fecha; si no, aparece en Datos a corregir).
    /// </summary>
    public async Task<(string? Error, string? Mensaje)> DecidirAsync(Contrato c, string decision, DateOnly fecha, ReglasContratos r)
    {
        if (!DecisionContrato.Nombres.ContainsKey(decision)) return ("Elegí la decisión.", null);
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        bool esBaja = DecisionContrato.Bajas.TryGetValue(decision, out var motivoBaja);
        if (esBaja && fecha > hoy) return ("La baja no puede tener fecha posterior a hoy: registrala ese día.", null);
        c.Decision = decision; c.DecisionFecha = fecha; c.DecisionPor = alcance.NombreUsuario;
        c.ModificadoPor = alcance.NombreUsuario; c.ModificadoEn = DateTime.UtcNow;
        string mensaje = $"Listo: {DecisionContrato.Nombres[decision]}.";
        if (decision == DecisionContrato.Continua)
        {
            var desde = (CalculoContratos.Fin(c, r) ?? fecha).AddDays(1);
            db.Contratos.Add(new Contrato
            {
                EmpleadoId = c.EmpleadoId, Modalidad = ModalidadContrato.Indeterminado, Inicio = desde,
                Notas = $"Pasó a tiempo indeterminado ({DecisionContrato.Nombres[decision]}, {fecha:dd/MM/yyyy}).",
                CreadoPor = alcance.NombreUsuario, CreadoEn = DateTime.UtcNow,
            });
            mensaje = $"Listo: continúa por tiempo indeterminado desde el {desde:dd/MM/yyyy}.";
        }
        await db.SaveChangesAsync();
        if (esBaja)
        {
            int n = await bajas.DarDeBajaAsync([c.EmpleadoId], fecha, motivoBaja!);
            mensaje = n > 0 ? $"Listo: {motivoBaja}. Se dio de baja en Asis desde el {fecha:dd/MM/yyyy}; si tiene vacaciones pendientes, liquidalas desde su ficha de vacaciones."
                : $"Listo: {motivoBaja}. La persona ya estaba dada de baja.";
        }
        return (null, mensaje);
    }

    /// <summary>Borra la decision (por ejemplo, cargada por error). Si habia pasado a indeterminado, se quita ese contrato.</summary>
    public async Task<string?> QuitarDecisionAsync(Contrato c)
    {
        if (c.Decision != null && DecisionContrato.Bajas.ContainsKey(c.Decision))
            return "La decisión dio la baja: para deshacerla, primero reactivá a la persona desde su ficha.";
        if (c.Decision == DecisionContrato.Continua)
        {
            var siguiente = await db.Contratos.Where(x => x.EmpleadoId == c.EmpleadoId && x.Inicio > c.Inicio && x.Modalidad == ModalidadContrato.Indeterminado)
                .OrderBy(x => x.Inicio).FirstOrDefaultAsync();
            if (siguiente != null) db.Contratos.Remove(siguiente);
        }
        c.Decision = null; c.DecisionFecha = null; c.DecisionPor = null;
        c.ModificadoPor = alcance.NombreUsuario; c.ModificadoEn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return null;
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
