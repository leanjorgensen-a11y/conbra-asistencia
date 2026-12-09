namespace Asistencia.Datos.Calculo;

/// <summary>Una fichada efectiva de un empleado (origen: RELOJ, CRONOS o AJUSTE).</summary>
/// <param name="RelojId">Reloj donde se ficho (null en las agregadas a mano).</param>
/// <param name="Evento">Codigo del reloj con el metodo de identificacion (ver <see cref="Marca.Metodo"/>).</param>
public sealed record Marca(DateTime FechaHora, string Origen, long OrigenId, int? RelojId = null, int? Evento = null)
{
    /// <summary>
    /// Como se identifico la persona. Codigos del HF19N (los mismos en el historial de Cronos), confirmados cruzando las
    /// fichadas con lo enrolado de cada persona: 30 cara, 1 huella, 3 tarjeta; desde el mediodia el reloj les suma 406.
    /// </summary>
    public string? Metodo => Evento switch { 30 or 436 => "cara", 1 or 407 => "huella", 3 or 409 => "tarjeta", _ => null };
}

/// <summary>Novedad horaria vigente del empleado (salida al medico, tramite, ...).</summary>
public sealed record IntervaloJustificado(long Id, DateTime Desde, DateTime Hasta, int JustificacionId);

/// <summary>
/// Periodo trabajado: de una entrada a su salida. Si falta la salida (o la entrada), la fichada
/// quedo suelta y el dia requiere revision.
/// </summary>
public sealed record Tramo(Marca? Entrada, Marca? Salida)
{
    public bool Completo => Entrada != null && Salida != null;
    public int Minutos => Completo ? (int)(Salida!.FechaHora - Entrada!.FechaHora).TotalMinutes : 0;
    public DateTime Inicio => (Entrada ?? Salida)!.FechaHora;
    public DateTime Fin => (Salida ?? Entrada)!.FechaHora;
}

/// <summary>
/// Tiempo fuera entre dos tramos de la misma jornada (por ejemplo el almuerzo o una salida al medico),
/// con las novedades horarias que lo cubren.
/// </summary>
public sealed record Intervalo(DateTime Desde, DateTime Hasta, IReadOnlyList<IntervaloJustificado> Novedades)
{
    public int Minutos => (int)(Hasta - Desde).TotalMinutes;
    public bool Justificado => Novedades.Count > 0;

    /// <summary>Hasta donde la cubren las novedades sin cortes desde que salio (Desde si ninguna arranca ahi).</summary>
    public DateTime CubiertaHasta
    {
        get
        {
            var t = Desde;
            foreach (var n in Novedades.OrderBy(n => n.Desde))
                if (n.Desde <= t && n.Hasta > t) t = n.Hasta;
            return t < Hasta ? t : Hasta;
        }
    }

    /// <summary>Minutos de la salida que ninguna novedad cubre.</summary>
    public int MinutosSinCubrir
    {
        get
        {
            int cubiertos = 0;
            var t = Desde;
            foreach (var n in Novedades.OrderBy(n => n.Desde))
            {
                var d = n.Desde > t ? n.Desde : t;
                var h = n.Hasta < Hasta ? n.Hasta : Hasta;
                if (h > d) { cubiertos += (int)(h - d).TotalMinutes; t = h; }
            }
            return Minutos - cubiertos;
        }
    }
}

/// <param name="Fuera">
/// Novedades horarias pegadas al principio o al final de la jornada, fuera de los tramos: llegó tarde o se retiró antes por
/// una consulta (salió a las 08:00 y no volvió; se cargó de 08:00 a 12:00).
/// </param>
public sealed record DiaFichado(
    DateOnly Fecha,
    IReadOnlyList<Marca> Marcas,
    IReadOnlyList<Marca> Duplicadas,
    IReadOnlyList<Tramo> Tramos,
    IReadOnlyList<Intervalo> Intervalos,
    IReadOnlyList<IntervaloJustificado>? Fuera = null,
    int TramoMinimo = DiaFichado.TramoMinimoPorDefecto)
{
    /// <summary>Margen para reconocer una novedad pegada a la entrada o a la salida (la cargaron a la hora del horario).</summary>
    public const int MargenFueraMinutos = 15;

    /// <summary>
    /// Un unico tramo mas corto que esto no es una jornada: casi siempre fichó dos veces la entrada o la salida (15:05 y
    /// 15:10) y le falta la otra. Se trata como fichada faltante, para corregirla antes de liquidar. Se cambia en Configuracion.
    /// </summary>
    public const int TramoMinimoPorDefecto = 30;

    /// <summary>
    /// Hay una fichada suelta (falta una entrada o una salida) o el dia es un solo tramo de minutos (fichó dos veces).
    /// Requiere revision.
    /// </summary>
    public bool Incompleto => Tramos.Any(t => !t.Completo) || Tramos is [{ Minutos: var m }] && m < TramoMinimo;
    public int MinutosTrabajados => Tramos.Sum(t => t.Minutos);
    public int MinutosTramoMasLargo => Tramos.Count == 0 ? 0 : Tramos.Max(t => t.Minutos);

    /// <summary>
    /// Las salidas durante el dia cubiertas enteras por novedades de estos motivos (laboratorio, consulta medica) cuentan como
    /// trabajadas: se unen los tramos de antes y de despues. Una salida cubierta en parte se sigue descontando entera.
    /// </summary>
    public DiaFichado ConSalidasTrabajadas(IReadOnlySet<int> motivos)
    {
        if (Tramos.Count < 2 || Incompleto || motivos.Count == 0) return this;
        bool Cuenta(Intervalo i) => i.Novedades.Count > 0 && i.Novedades.All(n => motivos.Contains(n.JustificacionId)) && i.MinutosSinCubrir == 0;
        var tramos = new List<Tramo> { Tramos[0] };
        var intervalos = new List<Intervalo>();
        for (int k = 1; k < Tramos.Count; k++)
        {
            var hueco = Intervalos.FirstOrDefault(i => i.Desde == tramos[^1].Fin && i.Hasta == Tramos[k].Inicio);
            if (hueco != null && Cuenta(hueco)) tramos[^1] = new Tramo(tramos[^1].Entrada, Tramos[k].Salida);
            else
            {
                if (hueco != null) intervalos.Add(hueco);
                tramos.Add(Tramos[k]);
            }
        }
        return tramos.Count == Tramos.Count ? this : this with { Tramos = tramos, Intervalos = intervalos };
    }

    /// <summary>El dia como un solo tramo, de la primera a la ultima fichada: las salidas durante el dia no se descuentan.</summary>
    public DiaFichado SinSalidas() => Tramos.Count > 1 && !Incompleto
        ? this with { Tramos = [new Tramo(Tramos[0].Entrada, Tramos[^1].Salida)], Intervalos = [] }
        : this;
}

/// <summary>Limites que usa el armado de jornadas (configurables).</summary>
// MaxMinutosTurno: 18 h (antes 16): Lencina trabajo 05:54-23:00 el 25/09/2026 y no habia forma de cargarlo. Igual, mas de 13 h
// se penaliza: un turno de 16 a 18 h solo se arma cuando la otra opcion es dejar dos fichadas sueltas.
public sealed record ReglasArmado(int MinutosDuplicado = 5, int MaxMinutosTurno = 18 * 60, int MinutosEntreJornadas = 6 * 60,
    int TramoMinimoMinutos = DiaFichado.TramoMinimoPorDefecto);

/// <summary>
/// Arma las jornadas de un empleado a partir de sus fichadas efectivas, sin cortar a la medianoche
/// (turnos tarde y noche que terminan al dia siguiente):
/// 1. Descarta repetidas: una fichada a menos de <c>MinutosDuplicado</c> de la anterior.
/// 2. Decide cual fichada es entrada y cual salida mirando toda la secuencia: busca la combinacion
///    con menos fichadas sueltas y, a igualdad, con menos tiempo trabajado (turnos cortos y
///    descansos largos). Un turno no puede durar mas de <c>MaxMinutosTurno</c>.
/// 3. Agrupa en una misma jornada los tramos separados por menos de <c>MinutosEntreJornadas</c>
///    (almuerzo, salida al medico). La jornada toma la fecha de su primera fichada.
/// 4. Los huecos dentro de la jornada son intervalos fuera, con las novedades horarias que los cubren.
/// No sabe nada de conceptos ni de horas extras: eso lo calcula la etapa siguiente.
/// </summary>
public static class ArmadorJornadas
{
    // Costo de dejar una fichada suelta: mayor que cualquier turno normal (hasta 13 horas), asi solo se deja
    // suelta cuando no hay forma razonable de emparejarla. Pero no tanto como para preferir encadenar varios
    // turnos de 15 horas: si se olvido la entrada del martes (16:45 queda sola), emparejar 16:45 con la entrada del
    // miercoles corre toda la semana una posicion (salida con entrada); es mas simple una fichada suelta.
    private const long CostoSuelta = 2_000;
    /// <summary>Un turno de mas de esto se penaliza (cada minuto de mas vale 10): casi siempre es un emparejado corrido.</summary>
    private const long TurnoLargoMinutos = 13 * 60;
    // Ante la duda, se supone que faltó la salida (el olvido más comun) y no la entrada.
    private const long CostoSalidaSinEntrada = CostoSuelta + 1;

    /// <param name="ahora">
    /// La hora actual, para el dia en curso: si la ultima fichada es de hace menos de un turno maximo, puede ser una entrada
    /// sin salida porque la persona sigue trabajando (no es una fichada suelta). Sin ella (null), todo se arma como dia cerrado.
    /// </param>
    public static IReadOnlyList<DiaFichado> Armar(
        IEnumerable<Marca> marcas,
        IReadOnlyCollection<IntervaloJustificado>? novedades = null,
        ReglasArmado? reglas = null,
        DateTime? ahora = null)
    {
        reglas ??= new ReglasArmado();
        novedades ??= [];

        var validas = new List<Marca>();
        var duplicadas = new List<Marca>();
        foreach (var m in marcas.OrderBy(m => m.FechaHora))
        {
            if (validas.Count > 0 && (m.FechaHora - validas[^1].FechaHora).TotalMinutes < reglas.MinutosDuplicado)
                duplicadas.Add(m);
            else
                validas.Add(m);
        }

        bool enCurso = ahora is DateTime a && validas.Count > 0 && validas[^1].FechaHora <= a
            && (a - validas[^1].FechaHora).TotalMinutes < reglas.MaxMinutosTurno;
        var tramos = Emparejar(validas, reglas.MaxMinutosTurno, enCurso);

        // Agrupar tramos en jornadas.
        var grupos = new List<List<Tramo>>();
        foreach (var t in tramos)
        {
            if (grupos.Count > 0 && (t.Inicio - grupos[^1][^1].Fin).TotalMinutes < reglas.MinutosEntreJornadas)
                grupos[^1].Add(t);
            else
                grupos.Add([t]);
        }

        var dias = new List<DiaFichado>();
        foreach (var g in grupos)
        {
            var fecha = DateOnly.FromDateTime(g[0].Inicio);
            var inicio = g[0].Inicio;
            var fin = g[^1].Fin;
            var intervalos = new List<Intervalo>();
            for (int i = 0; i + 1 < g.Count; i++)
            {
                if (g[i].Salida == null || g[i + 1].Entrada == null) continue;
                var desde = g[i].Salida!.FechaHora;
                var hasta = g[i + 1].Entrada!.FechaHora;
                var cubren = novedades.Where(n => n.Desde < hasta && n.Hasta > desde).OrderBy(n => n.Desde).ToList();
                intervalos.Add(new Intervalo(desde, hasta, cubren));
            }
            var enIntervalos = intervalos.SelectMany(x => x.Novedades).ToHashSet();
            var entrada = g[0].Entrada?.FechaHora;
            var salida = g[^1].Salida?.FechaHora;
            var fuera = novedades.Where(n => !enIntervalos.Contains(n) && (
                    salida is DateTime s && n.Desde >= s.AddMinutes(-DiaFichado.MargenFueraMinutos) && n.Desde < s.AddMinutes(reglas.MinutosEntreJornadas)
                    || entrada is DateTime en && n.Hasta <= en.AddMinutes(DiaFichado.MargenFueraMinutos) && n.Hasta > en.AddMinutes(-reglas.MinutosEntreJornadas)))
                .OrderBy(n => n.Desde).ToList();
            var marcasDia = g.SelectMany(t => new[] { t.Entrada, t.Salida }).OfType<Marca>().ToList();
            var duplicadasDia = duplicadas.Where(d => d.FechaHora >= inicio && d.FechaHora <= fin.AddMinutes(reglas.MinutosDuplicado)).ToList();

            // Dos jornadas que empiezan el mismo dia (por ejemplo, una fichada suelta a la mañana y un
            // turno a la noche) se muestran juntas en ese dia.
            if (dias.Count > 0 && dias[^1].Fecha == fecha)
            {
                var anterior = dias[^1];
                dias[^1] = new DiaFichado(fecha, [.. anterior.Marcas, .. marcasDia], [.. anterior.Duplicadas, .. duplicadasDia],
                    [.. anterior.Tramos, .. g], [.. anterior.Intervalos, .. intervalos], [.. anterior.Fuera ?? [], .. fuera.Except(anterior.Fuera ?? [])], reglas.TramoMinimoMinutos);
            }
            else
                dias.Add(new DiaFichado(fecha, marcasDia, duplicadasDia, g, intervalos, fuera, reglas.TramoMinimoMinutos));
        }
        return dias;
    }

    /// <summary>
    /// Asigna a cada fichada el papel de entrada o salida con programacion dinamica.
    /// Estados despues de cada fichada: "cerrado" (no hay turno abierto) o "abierto" (la fichada
    /// actual es una entrada sin salida todavia).
    /// </summary>
    private static List<Tramo> Emparejar(List<Marca> m, int maxMinutosTurno, bool enCurso = false)
    {
        int n = m.Count;
        if (n == 0) return [];
        const long Inf = long.MaxValue / 4;
        // costo[i, 0] = cerrado despues de la fichada i; costo[i, 1] = abierto (i es entrada)
        var costo = new long[n, 2];
        var previo = new (int Estado, char Rol)[n, 2]; // Rol: 'E' entrada, 'S' salida, 'X' salida suelta, 'R' reemplaza entrada suelta

        costo[0, 0] = CostoSalidaSinEntrada; previo[0, 0] = (-1, 'X'); // la primera fichada como salida sin entrada
        costo[0, 1] = 0; previo[0, 1] = (-1, 'E');
        for (int i = 1; i < n; i++)
        {
            costo[i, 0] = costo[i, 1] = Inf;
            long duracion = (long)(m[i].FechaHora - m[i - 1].FechaHora).TotalMinutes;
            // Cerrado -> entrada
            Mejor(i, 1, costo[i - 1, 0], 0, 'E');
            // Cerrado -> salida suelta (sin entrada)
            Mejor(i, 0, costo[i - 1, 0] + CostoSalidaSinEntrada, 0, 'X');
            // Abierto -> salida (si el turno no es demasiado largo)
            if (duracion <= maxMinutosTurno)
                Mejor(i, 0, costo[i - 1, 1] + duracion + Math.Max(0, duracion - TurnoLargoMinutos) * 10, 1, 'S');
            // Abierto -> la entrada anterior queda suelta y esta es una nueva entrada
            Mejor(i, 1, costo[i - 1, 1] + CostoSuelta, 1, 'R');
        }

        void Mejor(int i, int estado, long valor, int desde, char rol)
        {
            if (valor < costo[i, estado]) { costo[i, estado] = valor; previo[i, estado] = (desde, rol); }
        }

        // Terminar con un turno abierto cuesta como cualquier fichada suelta: asi no conviene emparejar
        // mal todo lo anterior para dejar la ultima abierta. Salvo en el dia en curso: ahi la ultima entrada
        // abierta es lo normal (sigue trabajando) y no una fichada suelta. Asi 08:04, 12:38, 13:39 se arma
        // 08:04-12:38 y 13:39 en curso, en lugar de "falta la salida de las 08:04" y 12:38-13:39 trabajado.
        int e = costo[n - 1, 1] + (enCurso ? 0 : CostoSuelta) < costo[n - 1, 0] ? 1 : 0;
        var roles = new char[n];
        for (int i = n - 1; i >= 0; i--)
        {
            var (desde, rol) = previo[i, e];
            roles[i] = rol;
            e = desde;
        }

        var tramos = new List<Tramo>();
        for (int i = 0; i < n; i++)
        {
            switch (roles[i])
            {
                case 'X': tramos.Add(new Tramo(null, m[i])); break;
                case 'S': tramos[^1] = new Tramo(tramos[^1].Entrada, m[i]); break;
                default: tramos.Add(new Tramo(m[i], null)); break; // 'E' y 'R'
            }
        }
        return tramos;
    }
}
