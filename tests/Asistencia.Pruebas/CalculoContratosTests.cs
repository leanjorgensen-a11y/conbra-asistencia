using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;

namespace Asistencia.Pruebas;

/// <summary>Las mismas reglas que la planilla de vencimientos de contratos que armo RRHH.</summary>
public class CalculoContratosTests
{
    static readonly ReglasContratos R = new();
    static readonly DateOnly Hoy = new(2026, 10, 13);
    static Contrato C(string modalidad, string inicio, string? fin = null, string? decision = null) => new()
    {
        Modalidad = modalidad, Inicio = DateOnly.Parse(inicio), Fin = fin == null ? null : DateOnly.Parse(fin), Decision = decision,
    };

    [Fact]
    public void Periodo_de_prueba_vence_a_los_180_dias()
    {
        var c = C(ModalidadContrato.Prueba, "2026-05-01");
        Assert.Equal(new DateOnly(2026, 10, 28), CalculoContratos.Fin(c, R)); // 01/05 + 180
        var e = CalculoContratos.Estado(c, R, Hoy);
        Assert.Equal(("decidir", "Vence en 15 días"), (e.Clave, e.Texto)); // dentro de los 25 dias de aviso
    }

    [Fact]
    public void Estados_segun_el_vencimiento_y_la_decision()
    {
        Assert.Equal("vigente", CalculoContratos.Estado(C(ModalidadContrato.PlazoFijo, "2026-09-01", "2027-03-01"), R, Hoy).Clave);
        Assert.Equal("vencido", CalculoContratos.Estado(C(ModalidadContrato.Eventual, "2026-07-01", "2026-10-01"), R, Hoy).Clave);
        Assert.Equal("sinfecha", CalculoContratos.Estado(C(ModalidadContrato.Eventual, "2026-07-01"), R, Hoy).Clave);
        Assert.Equal("finalizado", CalculoContratos.Estado(C(ModalidadContrato.Eventual, "2026-07-01", "2026-10-01", DecisionContrato.Vence), R, Hoy).Clave);
        Assert.Equal("continua", CalculoContratos.Estado(C(ModalidadContrato.Prueba, "2026-05-01", null, DecisionContrato.Continua), R, Hoy).Clave);
        Assert.Equal("baja", CalculoContratos.Estado(C(ModalidadContrato.Prueba, "2026-05-01", null, DecisionContrato.Renuncia), R, Hoy).Clave);
        Assert.Equal("sinvenc", CalculoContratos.Estado(C(ModalidadContrato.Indeterminado, "2020-01-01"), R, Hoy).Clave);
    }

    [Fact]
    public void Evaluacion_a_los_90_dias_y_consulta_antes_de_vencer()
    {
        var c = C(ModalidadContrato.Prueba, "2026-05-01");
        var e = CalculoContratos.Estado(c, R, Hoy);
        Assert.Equal("pendiente", CalculoContratos.Evaluacion(c, e, R, Hoy)!.Clave);       // 30/07
        Assert.Equal(new DateOnly(2026, 10, 3), CalculoContratos.Consulta(c, e, R, Hoy)!.Fecha); // 25 dias antes del 28/10
        Assert.True(CalculoContratos.Pendiente(c, R, Hoy));
        // Indeterminado: sin evaluacion (salvo que se configure) y sin consulta
        var ind = C(ModalidadContrato.Indeterminado, "2026-09-01");
        Assert.Null(CalculoContratos.Evaluacion(ind, CalculoContratos.Estado(ind, R, Hoy), R, Hoy));
        Assert.NotNull(CalculoContratos.Evaluacion(ind, CalculoContratos.Estado(ind, R, Hoy), R with { EvaluarIndeterminados = true }, Hoy));
    }
}
