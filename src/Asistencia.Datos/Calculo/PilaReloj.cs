using Asistencia.Datos.Entidades;

namespace Asistencia.Datos.Calculo;

/// <summary>
/// Relojes que pierden la hora seguido: casi seguro tienen la pila interna gastada y cada corte de luz los deja con la hora
/// mal hasta que Asis los corrige. Se cuentan los dias en que una puesta en hora encontro un desfase grande
/// (<see cref="Reloj.DesfaseGrandeSegundos"/>); desde <see cref="VecesParaAviso"/> dias en los ultimos
/// <see cref="DiasMirados"/> se avisa en Estado del sistema. Cuando se cambia la pila y deja de pasar, el aviso se va solo.
/// </summary>
public static class PilaReloj
{
    public const int DiasMirados = 30;
    public const int VecesParaAviso = 2;

    /// <summary>Una perdida de hora por dia (la de mayor desfase), la mas nueva primero.</summary>
    public static List<RelojAjuste> Perdidas(IEnumerable<RelojAjuste> ajustes, DateTime ahora) =>
        ajustes.Where(a => a.En > ahora.AddDays(-DiasMirados) && a.DesfaseSegundos is int d && Math.Abs(d) > Reloj.DesfaseGrandeSegundos)
            .GroupBy(a => a.En.Date)
            .Select(g => g.OrderByDescending(a => Math.Abs(a.DesfaseSegundos!.Value)).First())
            .OrderByDescending(a => a.En).ToList();

    public static bool HayQueCambiarla(IEnumerable<RelojAjuste> ajustes, DateTime ahora) => Perdidas(ajustes, ahora).Count >= VecesParaAviso;

    /// <summary>"18/11 atrasaba 7 h · 12/11 adelantaba 3 h".</summary>
    public static string Detalle(IEnumerable<RelojAjuste> perdidas) =>
        string.Join(" · ", perdidas.Select(a => $"{a.En:dd/MM} {HoraReloj.Texto(a.DesfaseSegundos, pasado: true)}"));
}
