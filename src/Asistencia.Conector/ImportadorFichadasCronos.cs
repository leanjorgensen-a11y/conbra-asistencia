using System.Globalization;
using Asistencia.Datos;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Asistencia.Conector;

public sealed record ResultadoFichadasCronos(bool Completo, int Leidas, int Nuevas, int Actualizadas,
    int MarcadasBorradas, int Omitidas);

/// <summary>
/// Copia el historial de fichadas de Cronos a fichadas_cronos. Cronos se lee en modo solo lectura.
/// Incremental: trae solo las fichadas con idfichada mayor al ultimo importado.
/// Completo: vuelve a leer todo, refleja correcciones manuales hechas en Cronos y marca
/// (no borra) las que ya no existen alli.
/// Requiere que los relojes ya esten sincronizados (ImportadorCronos).
/// </summary>
public sealed class ImportadorFichadasCronos(AsistenciaContext db, IConfiguration config,
    ILogger<ImportadorFichadasCronos> log)
{
    public async Task<ResultadoFichadasCronos> ImportarAsync(bool completo, CancellationToken ct)
    {
        var cadena = new NpgsqlConnectionStringBuilder(config.GetConnectionString("CronosLectura")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:CronosLectura."))
        {
            Options = "-c default_transaction_read_only=on",
            CommandTimeout = 0,
        };

        var relojes = await db.Relojes.Where(r => r.CronosId != null)
            .ToDictionaryAsync(r => (long)r.CronosId!.Value, r => r.Id, ct);
        long desde = completo ? 0 : await db.FichadasCronos.MaxAsync(f => (long?)f.CronosId, ct) ?? 0;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var con = (NpgsqlConnection)db.Database.GetDbConnection();
        await using (var cmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE tmp_fichadas_cronos (
                cronos_id bigint PRIMARY KEY, reloj_id integer, numero_reloj integer,
                cronos_id_persona integer, fecha_hora timestamp, evento integer) ON COMMIT DROP
            """, con))
            await cmd.ExecuteNonQueryAsync(ct);

        int leidas = 0, omitidas = 0;
        await using (var cronos = new NpgsqlConnection(cadena.ConnectionString))
        {
            await cronos.OpenAsync(ct);
            await using var sel = new NpgsqlCommand(
                """
                SELECT idfichada, fichada_fecha, fichada_hora, fichada_numero, fichada_evento,
                       fichada_idpersona, fichada_idreloj
                FROM fichadas WHERE idfichada > @desde ORDER BY idfichada
                """, cronos);
            sel.Parameters.AddWithValue("desde", desde);
            await using var rd = await sel.ExecuteReaderAsync(ct);
            await using var copy = await con.BeginBinaryImportAsync(
                "COPY tmp_fichadas_cronos (cronos_id, reloj_id, numero_reloj, cronos_id_persona, fecha_hora, evento) FROM STDIN (FORMAT BINARY)", ct);

            while (await rd.ReadAsync(ct))
            {
                leidas++;
                long id = rd.GetInt64(0);
                var fechaTxt = rd.IsDBNull(1) ? null : rd.GetString(1);
                int? minutos = rd.IsDBNull(2) ? null : rd.GetInt32(2);
                var numeroTxt = rd.IsDBNull(3) ? null : rd.GetString(3).Trim();
                if (!DateTime.TryParseExact(fechaTxt, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
                    || minutos is not (>= 0 and < 1440)
                    || !int.TryParse(numeroTxt, NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
                {
                    omitidas++;
                    log.LogWarning("Fichada Cronos {Id} omitida: fecha {Fecha}, hora {Hora}, numero {Numero}",
                        id, fechaTxt, minutos, numeroTxt);
                    continue;
                }
                int? evento = int.TryParse(rd.IsDBNull(4) ? null : rd.GetString(4).Trim(),
                    NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ev) ? ev : null;
                int? persona = rd.IsDBNull(5) || rd.GetInt64(5) <= 0 ? null : (int)rd.GetInt64(5);
                int? reloj = !rd.IsDBNull(6) && relojes.TryGetValue(rd.GetInt64(6), out var rl) ? rl : null;

                await copy.StartRowAsync(ct);
                await copy.WriteAsync(id, NpgsqlDbType.Bigint, ct);
                await Escribir(copy, reloj, ct);
                await copy.WriteAsync(numero, NpgsqlDbType.Integer, ct);
                await Escribir(copy, persona, ct);
                await copy.WriteAsync(fecha.AddMinutes(minutos.Value), NpgsqlDbType.Timestamp, ct);
                await Escribir(copy, evento, ct);
            }
            await copy.CompleteAsync(ct);
        }

        int nuevas = 0, actualizadas = 0, borradas = 0;
        await using (var upsert = new NpgsqlCommand(
            """
            WITH cambios AS (
                INSERT INTO fichadas_cronos AS f
                    (cronos_id, reloj_id, numero_reloj, cronos_id_persona, fecha_hora, evento, borrada_en_cronos)
                SELECT cronos_id, reloj_id, numero_reloj, cronos_id_persona, fecha_hora, evento, false
                FROM tmp_fichadas_cronos
                ON CONFLICT (cronos_id) DO UPDATE SET
                    reloj_id = EXCLUDED.reloj_id, numero_reloj = EXCLUDED.numero_reloj,
                    cronos_id_persona = EXCLUDED.cronos_id_persona, fecha_hora = EXCLUDED.fecha_hora,
                    evento = EXCLUDED.evento, borrada_en_cronos = false, actualizada_en = now()
                WHERE (f.reloj_id, f.numero_reloj, f.cronos_id_persona, f.fecha_hora, f.evento, f.borrada_en_cronos)
                      IS DISTINCT FROM
                      (EXCLUDED.reloj_id, EXCLUDED.numero_reloj, EXCLUDED.cronos_id_persona, EXCLUDED.fecha_hora, EXCLUDED.evento, false)
                RETURNING (xmax = 0) AS insertada
            )
            SELECT count(*) FILTER (WHERE insertada), count(*) FILTER (WHERE NOT insertada) FROM cambios
            """, con))
        {
            upsert.CommandTimeout = 0;
            await using var rd = await upsert.ExecuteReaderAsync(ct);
            await rd.ReadAsync(ct);
            nuevas = (int)rd.GetInt64(0);
            actualizadas = (int)rd.GetInt64(1);
        }

        if (completo)
        {
            await using var marcar = new NpgsqlCommand(
                """
                UPDATE fichadas_cronos f SET borrada_en_cronos = true, actualizada_en = now()
                WHERE NOT f.borrada_en_cronos
                  AND NOT EXISTS (SELECT 1 FROM tmp_fichadas_cronos t WHERE t.cronos_id = f.cronos_id)
                """, con) { CommandTimeout = 0 };
            borradas = await marcar.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new ResultadoFichadasCronos(completo, leidas, nuevas, actualizadas, borradas, omitidas);
    }

    private static Task Escribir(NpgsqlBinaryImporter copy, int? valor, CancellationToken ct) =>
        valor is int v ? copy.WriteAsync(v, NpgsqlDbType.Integer, ct) : copy.WriteNullAsync(ct);
}
