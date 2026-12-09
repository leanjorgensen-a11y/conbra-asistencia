using System.Globalization;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Asistencia.Conector;

public sealed record ResultadoCronos(int Relojes, int Secciones, int Conceptos, int Justificaciones, int Feriados, int Horarios, int Jornadas,
    int Empleados, int CambiosDeHorario, int Novedades, int Omitidos);

/// <summary>
/// Trae de Cronos el padron, los horarios y sus catalogos. Cronos se lee en modo solo lectura.
/// Mientras ambos sistemas convivan, Cronos es la fuente: los registros con cronos_id se
/// sobrescriben en cada sincronizacion. No toma huellas ni plantillas faciales.
/// </summary>
public sealed partial class ImportadorCronos(AsistenciaContext db, IConfiguration config, ILogger<ImportadorCronos> log)
{
    private const int SinValor = -9999;
    private int omitidos;

    public async Task<ResultadoCronos> ImportarAsync(CancellationToken ct)
    {
        var cadena = new NpgsqlConnectionStringBuilder(config.GetConnectionString("CronosLectura")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:CronosLectura."))
        {
            Options = "-c default_transaction_read_only=on",
        };
        await using var cronos = new NpgsqlConnection(cadena.ConnectionString);
        await cronos.OpenAsync(ct);

        omitidos = 0;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        int relojes = await RelojesAsync(cronos, ct);
        var secciones = await SeccionesAsync(cronos, ct);
        var conceptos = await ConceptosAsync(cronos, ct);
        var justificaciones = await JustificacionesAsync(cronos, ct);
        int feriados = await FeriadosAsync(cronos, ct);
        var (horarios, jornadas) = await HorariosAsync(cronos, conceptos, ct);
        var (empleados, cambios) = await EmpleadosAsync(cronos, horarios, secciones, ct);
        int novedades = await NovedadesAsync(cronos, horarios, justificaciones, empleados, ct);
        await HistorialNovedadesAsync(cronos, ct);
        await tx.CommitAsync(ct);

        return new ResultadoCronos(relojes, secciones.Count, conceptos.Count, justificaciones.Count, feriados, horarios.Count, jornadas,
            empleados.Count, cambios, novedades, omitidos);
    }

    // ---- Catalogos -------------------------------------------------------------------------

    /// <summary>
    /// Relojes de Cronos (registradores). Si el reloj ya existe por haber importado su CSV
    /// (misma IP y numero de equipo), se completa con los datos de Cronos en lugar de duplicarlo.
    /// </summary>
    private async Task<int> RelojesAsync(NpgsqlConnection cronos, CancellationToken ct)
    {
        var existentes = await db.Relojes.ToListAsync(ct);
        int cantidad = 0;
        await foreach (var r in LeerAsync(cronos,
            "SELECT idreloj, rel_descripcion, rel_ip, rel_tcp, rel_numero, rel_activo FROM registradores", ct))
        {
            int id = (int)Long(r, 0);
            var ip = Txt(r, 2) ?? "";
            if (!int.TryParse(Txt(r, 4), out var numero)) { Omitir($"reloj {id} sin numero de equipo"); continue; }
            var reloj = existentes.FirstOrDefault(x => x.CronosId == id)
                ?? existentes.FirstOrDefault(x => x.CronosId == null && x.Ip == ip && x.NumeroEquipo == numero);
            if (reloj == null)
            {
                reloj = new Reloj { Nombre = "", Ip = ip, CreadoEn = DateTime.UtcNow };
                db.Relojes.Add(reloj);
                existentes.Add(reloj);
            }
            reloj.CronosId = id;
            cantidad++;
            if (!reloj.SincronizaCronos) continue; // se maneja en este sistema
            reloj.Nombre = Txt(r, 1) ?? $"Equipo {numero} ({ip})";
            reloj.Ip = ip;
            reloj.NumeroEquipo = numero;
            reloj.Puerto = Int(r, 3);
            reloj.Activo = !r.IsDBNull(5) && r.GetBoolean(5);
        }
        await db.SaveChangesAsync(ct);
        return cantidad;
    }

    /// <summary>Secciones (agrupacion1). La de codigo BAJAS agrupa al personal que ya no trabaja.</summary>
    private async Task<Dictionary<long, Seccion>> SeccionesAsync(NpgsqlConnection cronos, CancellationToken ct)
    {
        var existentes = await db.Secciones.Where(x => x.CronosId != null).ToDictionaryAsync(x => x.CronosId!.Value, ct);
        await foreach (var r in LeerAsync(cronos,
            "SELECT idagrupacion1, agrup1_codigo, agrup1_descripcion FROM agrupacion1", ct))
        {
            int id = (int)Long(r, 0);
            if (!existentes.TryGetValue(id, out var s))
            {
                s = new Seccion { Codigo = "", Descripcion = "", CronosId = id };
                db.Secciones.Add(s);
                existentes[id] = s;
            }
            if (!s.SincronizaCronos) continue; // se maneja en este sistema
            s.Codigo = Txt(r, 1) ?? id.ToString(CultureInfo.InvariantCulture);
            s.Descripcion = Txt(r, 2) ?? s.Codigo;
            s.EsBaja = s.Codigo.Equals("BAJAS", StringComparison.OrdinalIgnoreCase);
        }
        await db.SaveChangesAsync(ct);
        return existentes.ToDictionary(x => (long)x.Key, x => x.Value);
    }

    private async Task<Dictionary<long, int>> ConceptosAsync(NpgsqlConnection cronos, CancellationToken ct)
    {
        var existentes = await db.Conceptos.Where(x => x.CronosId != null).ToDictionaryAsync(x => x.CronosId!.Value, ct);
        await foreach (var r in LeerAsync(cronos,
            "SELECT idconcepto, con_codigo, con_etiqueta, con_tipo, con_ul, con_tolerancia FROM conceptos", ct))
        {
            int id = (int)Long(r, 0);
            if (!existentes.TryGetValue(id, out var c))
            {
                c = new Concepto { Codigo = "", Etiqueta = "", Tipo = "", CronosId = id };
                db.Conceptos.Add(c);
                existentes[id] = c;
            }
            c.Codigo = Txt(r, 1)!;
            c.Etiqueta = Txt(r, 2)!;
            c.Tipo = Txt(r, 3)!;
            c.UnidadMinutos = Int(r, 4) ?? 1;
            c.ToleranciaMinutos = Int(r, 5) ?? 0;
        }
        await db.SaveChangesAsync(ct);
        return existentes.ToDictionary(x => (long)x.Key, x => x.Value.Id);
    }

    private async Task<Dictionary<long, int>> JustificacionesAsync(NpgsqlConnection cronos, CancellationToken ct)
    {
        var existentes = await db.Justificaciones.Where(x => x.CronosId != null).ToDictionaryAsync(x => x.CronosId!.Value, ct);
        await foreach (var r in LeerAsync(cronos,
            "SELECT idjustificacion, jus_codigo, jus_descripcion, jus_pagahoras, jus_exportacion_horas, jus_exportacion_veces FROM justificaciones", ct))
        {
            int id = (int)Long(r, 0);
            if (!existentes.TryGetValue(id, out var j))
            {
                // Si ya se cargo a mano un motivo con el mismo codigo, se lo vincula en lugar de duplicarlo.
                var codigo = Txt(r, 1);
                j = await db.Justificaciones.FirstOrDefaultAsync(x => x.CronosId == null && x.Codigo == codigo, ct)
                    ?? db.Justificaciones.Add(new Justificacion { Codigo = "", Descripcion = "" }).Entity;
                j.CronosId = id;
                existentes[id] = j;
                if (j.Codigo == "")
                {
                    j.Codigo = Txt(r, 1)!;
                    j.Descripcion = Txt(r, 2)!;
                    j.PagaHoras = Si(r, 3);
                }
            }
            // Codigo, nombre y si paga se editan en Asis (Configuracion > Motivos): Cronos solo los da al crearlo.
            j.ExportacionHoras = Txt(r, 4);
            j.ExportacionVeces = Txt(r, 5);
        }
        await db.SaveChangesAsync(ct);
        return existentes.ToDictionary(x => (long)x.Key, x => x.Value.Id);
    }

    private async Task<int> FeriadosAsync(NpgsqlConnection cronos, CancellationToken ct)
    {
        var existentes = await db.Feriados.Where(x => x.CronosId != null).ToDictionaryAsync(x => x.CronosId!.Value, ct);
        await foreach (var r in LeerAsync(cronos,
            "SELECT idferiado, fer_fechastr, fer_descripcion, fer_paganormales, fer_pagaferiado, fer_cruce_dia FROM feriados", ct))
        {
            int id = (int)Long(r, 0);
            var fecha = Fecha(Txt(r, 1));
            if (fecha == null) { Omitir($"feriado {id} sin fecha valida"); continue; }
            if (!existentes.TryGetValue(id, out var f))
            {
                // Si ya se cargo a mano un feriado ese dia, se lo vincula en lugar de duplicarlo.
                f = await db.Feriados.FirstOrDefaultAsync(x => x.CronosId == null && x.Fecha == fecha.Value, ct)
                    ?? db.Feriados.Add(new Feriado { Descripcion = "" }).Entity;
                f.CronosId = id;
                existentes[id] = f;
            }
            if (!f.SincronizaCronos) continue; // editado o quitado en el panel: Cronos ya no lo cambia
            f.Fecha = fecha.Value;
            f.Descripcion = Txt(r, 2) ?? "";
            f.PagaNormales = Si(r, 3);
            f.PagaFeriado = Si(r, 4);
            f.CruceDia = Si(r, 5);
        }
        await db.SaveChangesAsync(ct);
        return existentes.Count;
    }

    // ---- Horarios y jornadas ---------------------------------------------------------------

    private async Task<(Dictionary<long, int> Horarios, int Jornadas)> HorariosAsync(NpgsqlConnection cronos,
        Dictionary<long, int> conceptos, CancellationToken ct)
    {
        var existentes = await db.Horarios.Include(h => h.Jornadas).Where(x => x.CronosId != null)
            .ToDictionaryAsync(x => x.CronosId!.Value, ct);
        var tipos = new Dictionary<long, string>();
        // "Optativa" se marca en este sistema: se conserva aunque Cronos vuelva a armar las jornadas.
        // Se reconoce por su numero en Cronos o, si se edito en el panel y volvio a Cronos, por horario y dias.
        var optativas = existentes.Values.SelectMany(h => h.Jornadas.Where(j => j.Optativa)
            .Select(j => j.CronosId != null ? $"{j.CronosTabla}/{j.CronosId}" : $"{h.Id}/{j.DiasSemana}/{j.DiasCiclo}")).ToHashSet();
        var compensables = existentes.Values.SelectMany(h => h.Jornadas.Where(j => j.Compensable)
            .Select(j => j.CronosId != null ? $"{j.CronosTabla}/{j.CronosId}" : $"{h.Id}/{j.DiasSemana}/{j.DiasCiclo}")).ToHashSet();

        await foreach (var r in LeerAsync(cronos,
            """
            SELECT idhorario, hor_codigo, hor_descripcion, hor_tipo, hor_calculo, hor_horasfijas,
                   hor_tole1, hor_tole2, hor_tols1, hor_tols2, hor_pausa_descontar, hor_pausa_paga_extra
            FROM horarios
            """, ct))
        {
            int id = (int)Long(r, 0);
            if (!existentes.TryGetValue(id, out var h))
            {
                h = new Horario { Codigo = "", Descripcion = "", Tipo = "", CronosId = id };
                db.Horarios.Add(h);
                existentes[id] = h;
            }
            var tipoCronos = Txt(r, 3);
            if (!h.SincronizaCronos) continue; // se maneja en este sistema: no se agrega a "tipos", asi tampoco se tocan sus jornadas
            tipos[id] = tipoCronos ?? "";
            h.Codigo = Txt(r, 1) ?? id.ToString(CultureInfo.InvariantCulture);
            h.Descripcion = Txt(r, 2) ?? "";
            // hor_tipo: 2 corrido, 3 flexible, 4 partido, 5 rotativo (corrido). Que sea rotativo se decide
            // mas abajo, segun sus jornadas: un flexible tambien puede rotar (jornadas por cantidad de dias).
            h.Tipo = tipoCronos switch
            {
                "3" => TipoHorario.Flexible,
                "4" => TipoHorario.Partido,
                _ => TipoHorario.Corrido,
            };
            h.Calculo = Txt(r, 4);
            h.HorasFijasMinutos = Valor(Int(r, 5)) is > 0 and var hf ? hf : null;
            h.ToleranciaEntrada1 = Int(r, 6) ?? 0;
            h.ToleranciaEntrada2 = Int(r, 7) ?? 0;
            h.ToleranciaSalida1 = Int(r, 8) ?? 0;
            h.ToleranciaSalida2 = Int(r, 9) ?? 0;
            h.PausaDescuento = Txt(r, 10)?.ToUpperInvariant() switch
            {
                "T" => DescuentoPausa.Teorica,
                "R" => DescuentoPausa.Real,
                _ => DescuentoPausa.No,
            };
            h.PausaPagaExtra = Si(r, 11);
            h.Activo = true;
            h.Jornadas.Clear();
        }
        // Horarios borrados en Cronos: se conservan inactivos (pueden estar en asignaciones historicas).
        foreach (var (idCronos, h) in existentes)
            if (!tipos.ContainsKey(idCronos) && h.SincronizaCronos) h.Activo = false;

        int? C(int? idCronos) => idCronos is > 0 && conceptos.TryGetValue(idCronos.Value, out var c) ? c : null;

        // Cronos guarda en tres tablas segun el tipo; cada horario usa solo la de su tipo.
        // Las jornadas de horarios ya borrados en Cronos se ignoran.
        int jornadas = 0;
        await foreach (var r in LeerAsync(cronos,
            """
            SELECT idjornada, jor_idhorario, jor_diasnum, jor_diasstr, jor_e1, jor_s1, NULL::int, NULL::int,
                   jor_exe, jor_exs, jor_pausa_e, jor_pausa_s, jor_pausa_tiempo, jor_ext1, jor_ext2, jor_ext3, 'corridas'
            FROM jornadas_corridas
            UNION ALL
            SELECT idjornada, jor_idhorario, jor_diasnum, jor_diasstr, jor_e1, jor_s1, jor_e2, jor_s2,
                   jor_exe, jor_exs, NULL, NULL, NULL, jor_ext1, jor_ext2, jor_ext3, 'partidas'
            FROM jornadas_partidas
            ORDER BY 2, 1
            """, ct))
        {
            long idHorario = Long(r, 1);
            var tabla = Txt(r, 16)!;
            if (!tipos.TryGetValue(idHorario, out var tipo)) continue;
            if (tipo == "3" || (tabla == "partidas") != (tipo == "4")) continue;
            var h = existentes[(int)idHorario];
            h.Jornadas.Add(new Jornada
            {
                Orden = h.Jornadas.Count + 1,
                DiasCiclo = Int(r, 2) is > 0 and var dc ? dc : null,
                DiasSemana = Dias(Txt(r, 3)),
                Entrada1 = Valor(Int(r, 4)), Salida1 = Valor(Int(r, 5)),
                Entrada2 = Valor(Int(r, 6)), Salida2 = Valor(Int(r, 7)),
                VentanaDesde = Valor(Int(r, 8)), VentanaHasta = Valor(Int(r, 9)),
                PausaDesde = Valor(Int(r, 10)), PausaHasta = Valor(Int(r, 11)),
                PausaMinutos = Int(r, 12) is > 0 and var pm ? pm : null,
                ConceptoAntesId = C(Int(r, 13)), ConceptoDentroId = C(Int(r, 14)), ConceptoDespuesId = C(Int(r, 15)),
                CronosId = (int)Long(r, 0),
                CronosTabla = tabla,
            });
            jornadas++;
        }

        await foreach (var r in LeerAsync(cronos,
            """
            SELECT idjornada, jor_idhorario, jor_diasnum, jor_diasstr, jor_concepto1, jor_cantidad1,
                   jor_concepto2, jor_cantidad2, jor_concepto3, jor_cantidad3, jor_entrada_tope,
                   jor_entradaminima, jor_cambio_dia
            FROM jornadas_flexibles ORDER BY jor_idhorario, idjornada
            """, ct))
        {
            long idHorario = Long(r, 1);
            if (!tipos.TryGetValue(idHorario, out var tipo) || tipo != "3") continue;
            var h = existentes[(int)idHorario];
            h.Jornadas.Add(new Jornada
            {
                Orden = h.Jornadas.Count + 1,
                DiasCiclo = Int(r, 2) is > 0 and var dc ? dc : null,
                DiasSemana = Dias(Txt(r, 3)),
                Concepto1Id = C(Int(r, 4)), Cantidad1 = C(Int(r, 4)) == null ? null : Int(r, 5),
                Concepto2Id = C(Int(r, 6)), Cantidad2 = C(Int(r, 6)) == null ? null : Int(r, 7),
                Concepto3Id = C(Int(r, 8)), Cantidad3 = C(Int(r, 8)) == null ? null : Int(r, 9),
                EntradaTope = Valor(Int(r, 10)),
                EntradaMinima = Valor(Int(r, 11)),
                CambioDia = Int(r, 12) is > 0 and var cd ? cd : null,
                CronosId = (int)Long(r, 0),
                CronosTabla = "flexibles",
            });
            jornadas++;
        }

        foreach (var h in existentes.Values)
            foreach (var j in h.Jornadas)
            {
                if (optativas.Contains($"{j.CronosTabla}/{j.CronosId}") || optativas.Contains($"{h.Id}/{j.DiasSemana}/{j.DiasCiclo}")) j.Optativa = true;
                if (compensables.Contains($"{j.CronosTabla}/{j.CronosId}") || compensables.Contains($"{h.Id}/{j.DiasSemana}/{j.DiasCiclo}")) j.Compensable = true;
            }
        foreach (var (idCronos, h) in existentes)
            if (tipos.ContainsKey(idCronos))
                h.Rotativo = tipos[idCronos] == "5" || h.Jornadas.Any(j => j.DiasCiclo != null);

        await db.SaveChangesAsync(ct);
        return (existentes.ToDictionary(x => (long)x.Key, x => x.Value.Id), jornadas);
    }

    // ---- Empleados y su horario habitual -----------------------------------------------------

    private async Task<(Dictionary<long, int> Empleados, int Cambios)> EmpleadosAsync(NpgsqlConnection cronos,
        Dictionary<long, int> horarios, Dictionary<long, Seccion> secciones, CancellationToken ct)
    {
        var porNumero = await db.Empleados.ToDictionaryAsync(e => e.NumeroReloj, ct);
        var personas = new List<(Empleado Empleado, long IdCronos, long? Horario, DateOnly? InicioRotacion)>();
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        await foreach (var r in LeerAsync(cronos,
            """
            SELECT idpersona, per_numero, per_apellido, per_nombre, per_legajo, per_cuil,
                   per_fecha_alta, per_fecha_baja, per_extras, per_sabado_ingles, per_horario, per_agrupacion1,
                   per_inicio_rotacion
            FROM personas WHERE per_tipo_persona = 0
            """, ct))
        {
            var numero = Int(r, 1);
            if (numero == null) { Omitir($"persona {Long(r, 0)} sin numero de reloj"); continue; }
            if (!porNumero.TryGetValue(numero.Value, out var e))
            {
                e = new Empleado { NumeroReloj = numero.Value, CreadoEn = DateTime.UtcNow };
                db.Empleados.Add(e);
                porNumero[numero.Value] = e;
            }
            e.CronosIdPersona = (int)Long(r, 0);
            // Los datos del legajo los lleva Asis (corregidos con la nomina): de Cronos solo se toma lo que Asis no tiene,
            // como en las altas. Un dato vacio en Cronos nunca borra nada.
            e.Apellido = Vacio(e.Apellido) ? Txt(r, 2) ?? e.Apellido : e.Apellido;
            e.Nombre = Vacio(e.Nombre) ? Txt(r, 3) ?? e.Nombre : e.Nombre;
            e.Legajo = Vacio(e.Legajo) ? Txt(r, 4) ?? e.Legajo : e.Legajo;
            e.Cuil = Vacio(e.Cuil) ? Txt(r, 5) ?? e.Cuil : e.Cuil;
            e.FechaAlta ??= Fecha(Txt(r, 6));
            if (e.ActivoDesdePanel == null) e.FechaBaja = Fecha(Txt(r, 7)); // una baja hecha en el panel manda
            if (!e.CondicionesDesdeAsis) // cambiados desde Asis: se conservan
            {
                e.CalculaExtras = Si(r, 8);
                e.SabadoIngles = Si(r, 9);
            }
            var seccion = !r.IsDBNull(11) && secciones.TryGetValue(Long(r, 11), out var sc) ? sc : null;
            // Sin sector en Cronos, o cambiado desde Asis: se conserva el de Asis.
            if (seccion != null && !e.SectorDesdeAsis) e.Seccion = seccion;
            // En Cronos la baja suele hacerse pasando a la persona a la seccion BAJAS, sin fecha de baja.
            e.Activo = e.ActivoDesdePanel ?? ((e.FechaBaja == null || e.FechaBaja > hoy) && seccion?.EsBaja != true);
            e.ActualizadoEn = DateTime.UtcNow;
            personas.Add((e, Long(r, 0), r.IsDBNull(10) ? null : Long(r, 10), Fecha(Txt(r, 12))));
        }
        await db.SaveChangesAsync(ct);

        // Horario habitual: si cambio en Cronos, se cierra la vigencia anterior y se abre una nueva desde hoy.
        // En la primera carga la vigencia arranca en la fecha de alta.
        var vigentes = await db.EmpleadoHorarios.Where(x => x.VigenteHasta == null)
            .ToDictionaryAsync(x => x.EmpleadoId, ct);
        int cambios = 0;
        foreach (var (e, idCronos, horarioCronos, inicioRotacion) in personas)
        {
            int? horario = horarioCronos is long hc && horarios.TryGetValue(hc, out var h) ? h : null;
            vigentes.TryGetValue(e.Id, out var actual);
            if (actual?.Usuario != null) continue; // asignado desde el panel: Cronos ya no lo cambia
            if (actual?.HorarioId == horario)
            {
                if (actual != null && inicioRotacion != null && actual.InicioRotacion != inicioRotacion) { actual.InicioRotacion = inicioRotacion; cambios++; }
                continue;
            }
            if (horario == null)
            {
                Omitir($"persona {idCronos} con horario {horarioCronos} inexistente");
                continue;
            }
            var desde = actual == null ? (e.FechaAlta ?? new DateOnly(2000, 1, 1)) : hoy;
            if (actual != null)
            {
                if (actual.VigenteDesde >= hoy) { actual.HorarioId = horario.Value; cambios++; continue; }
                actual.VigenteHasta = hoy.AddDays(-1);
            }
            db.EmpleadoHorarios.Add(new EmpleadoHorario
            {
                EmpleadoId = e.Id, HorarioId = horario.Value, VigenteDesde = desde, InicioRotacion = inicioRotacion,
            });
            cambios++;
        }
        await db.SaveChangesAsync(ct);

        return (personas.ToDictionary(p => p.IdCronos, p => p.Empleado.Id), cambios);
    }

    // ---- Novedades (justificaciones y cambios de horario por rango de fechas) -----------------

    private async Task<int> NovedadesAsync(NpgsqlConnection cronos, Dictionary<long, int> horarios,
        Dictionary<long, int> justificaciones, Dictionary<long, int> empleados, CancellationToken ct)
    {
        var existentes = await db.Novedades.Include(n => n.Empleados).Where(x => x.CronosId != null)
            .ToDictionaryAsync(x => x.CronosId!.Value, ct);
        var empleadosPorId = await db.Empleados.ToDictionaryAsync(e => e.Id, ct);

        var personasPorNovedad = new Dictionary<long, List<long>>();
        await foreach (var r in LeerAsync(cronos, "SELECT idnovedad, idpersona FROM rel_novedad_persona", ct))
        {
            if (!personasPorNovedad.TryGetValue(Long(r, 0), out var lista))
                personasPorNovedad[Long(r, 0)] = lista = [];
            lista.Add(Long(r, 1));
        }

        await foreach (var r in LeerAsync(cronos,
            """
            SELECT idnovedad, nov_tipo, nov_descripcion, nov_desdestr, nov_hastastr, nov_dias,
                   nov_horario, nov_justificacion, nov_anormalidad,
                   nov_fer_paga_normales, nov_fer_paga_extras, nov_fer_cruce_dia
            FROM novedades
            """, ct))
        {
            int id = (int)Long(r, 0);
            var desde = Fecha(Txt(r, 3));
            var hasta = Fecha(Txt(r, 4));
            if (desde == null || hasta == null) { Omitir($"novedad {id} sin fechas validas"); continue; }

            if (!existentes.TryGetValue(id, out var n))
            {
                n = new Novedad { Tipo = "", Descripcion = "", DiasSemana = "", CronosId = id };
                db.Novedades.Add(n);
                existentes[id] = n;
            }
            if (!n.SincronizaCronos) continue; // corregida en el panel: Cronos ya no la cambia
            n.Tipo = Txt(r, 1) ?? "";
            n.Descripcion = Txt(r, 2) ?? "";
            n.Desde = desde.Value;
            n.Hasta = hasta.Value;
            n.DiasSemana = Dias(Txt(r, 5));
            long? horarioCronos = r.IsDBNull(6) ? null : Long(r, 6);
            n.HorarioId = horarioCronos is > 0 && horarios.TryGetValue(horarioCronos.Value, out var h) ? h : null;
            if (horarioCronos is > 0 && n.HorarioId == null)
                Omitir($"novedad {id}: horario {horarioCronos} borrado en Cronos (se importa sin horario)");
            long? jusCronos = r.IsDBNull(7) ? null : Long(r, 7);
            n.JustificacionId = jusCronos is > 0 && justificaciones.TryGetValue(jusCronos.Value, out var j) ? j : null;
            n.Anormalidad = Int(r, 8);
            n.FeriadoPagaNormales = Si(r, 9);
            n.FeriadoPagaExtras = Si(r, 10);
            n.FeriadoCruceDia = Si(r, 11);

            n.Empleados.Clear();
            if (personasPorNovedad.TryGetValue(id, out var personas))
                foreach (var p in personas.Distinct())
                    if (empleados.TryGetValue(p, out var e))
                        n.Empleados.Add(empleadosPorId[e]);
        }
        await db.SaveChangesAsync(ct);
        return existentes.Count;
    }

    /// <summary>
    /// Quien cargo o edito cada novedad en Cronos, desde su auditoria. Trae solo los registros nuevos.
    /// Cronos anota el id en el texto: "id: 9763; Dsd: 14/09/2026; ..." (en las altas, en la segunda columna de texto).
    /// Los nombres de las columnas se toman de la tabla y se usan por posicion: id, fecha, usuario, modulo, accion, antes, despues.
    /// Si falla, se avisa y la sincronizacion sigue: es solo informativo.
    /// </summary>
    private async Task HistorialNovedadesAsync(NpgsqlConnection cronos, CancellationToken ct)
    {
        try
        {
            var col = new List<string>();
            await using (var cmd = new NpgsqlCommand("SELECT * FROM auditoria LIMIT 0", cronos))
            await using (var rd = await cmd.ExecuteReaderAsync(ct))
                for (int i = 0; i < rd.FieldCount; i++) col.Add('"' + rd.GetName(i).Replace("\"", "\"\"") + '"');
            if (col.Count < 7) { Omitir($"la auditoria tiene {col.Count} columnas y se esperaban 7: no se trae quien cargo las novedades"); return; }

            var usuarios = new Dictionary<long, string>();
            await foreach (var r in LeerAsync(cronos, "SELECT usuario_id, usuario_login, usuario_nombre, usuario_apellido FROM usuarios", ct))
                usuarios[Long(r, 0)] = $"{Txt(r, 2)} {Txt(r, 3)}".Trim() is { Length: > 0 } nombre ? nombre : Txt(r, 1) ?? $"usuario {Long(r, 0)}";

            long desde = await db.NovedadesCronosHistorial.MaxAsync(h => (long?)h.Id, ct) ?? 0;
            int nuevos = 0;
            await foreach (var r in LeerAsync(cronos,
                $"""
                SELECT {col[0]}, {col[1]}, {col[2]}, {col[4]}, {col[5]}, {col[6]} FROM auditoria
                WHERE trim({col[3]}::text) = 'Novedades' AND trim({col[4]}::text) IN ('Alta', 'Edicion') AND {col[0]}::bigint > {desde}
                """, ct))
            {
                var texto = Txt(r, 5) ?? Txt(r, 4);
                var id = texto == null ? null : RegexIdNovedad().Match(texto) is { Success: true } m ? m.Groups[1].Value : null;
                if (id == null) continue; // la fila de las personas de la novedad
                var fecha = r.GetValue(1) is DateTime d ? d
                    : DateTime.TryParse(Txt(r, 1), CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : (DateTime?)null;
                if (fecha == null) continue;
                long? usuario = r.IsDBNull(2) ? null : Long(r, 2);
                db.NovedadesCronosHistorial.Add(new NovedadCronosHistorial
                {
                    Id = Long(r, 0), CronosNovedadId = int.Parse(id, CultureInfo.InvariantCulture),
                    Fecha = DateTime.SpecifyKind(fecha.Value, DateTimeKind.Unspecified), Accion = Txt(r, 3)!,
                    Usuario = usuario is long u && usuarios.TryGetValue(u, out var n) ? n : usuario?.ToString(CultureInfo.InvariantCulture) ?? "(desconocido)",
                });
                nuevos++;
            }
            await db.SaveChangesAsync(ct);
            if (nuevos > 0) log.LogInformation("Cronos: {Cantidad} registros nuevos de quien cargo o edito novedades", nuevos);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidCastException or FormatException)
        {
            db.ChangeTracker.Entries<NovedadCronosHistorial>().Where(e => e.State == EntityState.Added).ToList().ForEach(e => e.State = EntityState.Detached);
            Omitir($"no se pudo leer quien cargo las novedades: {ex.Message}");
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\bid: *(\d+);")]
    private static partial System.Text.RegularExpressions.Regex RegexIdNovedad();

    // ---- Utilidades ------------------------------------------------------------------------

    private void Omitir(string motivo)
    {
        omitidos++;
        log.LogWarning("Cronos: {Motivo}", motivo);
    }

    private static async IAsyncEnumerable<NpgsqlDataReader> LeerAsync(NpgsqlConnection con, string sql,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, con);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) yield return rd;
    }

    private static long Long(NpgsqlDataReader r, int i) => Convert.ToInt64(r.GetValue(i), CultureInfo.InvariantCulture);
    private static int? Int(NpgsqlDataReader r, int i) =>
        r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
    private static int? Valor(int? v) => v == SinValor ? null : v;
    private static string? Txt(NpgsqlDataReader r, int i) =>
        r.IsDBNull(i) ? null : r.GetValue(i).ToString()!.Trim() is { Length: > 0 } s ? s : null;
    private static bool Vacio(string? s) => string.IsNullOrWhiteSpace(s);
    private static bool Si(NpgsqlDataReader r, int i) => Txt(r, i) is "S" or "s";
    private static string Dias(string? d) => d is { Length: 7 } && d.All(c => c is '0' or '1') ? d : "1111111";

    /// <summary>Fechas de Cronos en formato yyyyMMdd.</summary>
    private static DateOnly? Fecha(string? s) =>
        DateOnly.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
