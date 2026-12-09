using Asistencia.Datos;
using Asistencia.Datos.Carga;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Asistencia.Conector;

public sealed record ResultadoPlantillas(int EnCronos, int Nuevas, int Actualizadas, int SinEmpleado, int Invalidas);

/// <summary>
/// Copia a Asis las caras, huellas, tarjetas de proximidad y claves (PIN) que Cronos tiene de cada persona
/// (personas.per_tmpface, tabla huellas, personas.per_tarjeta y per_clave_reloj; la clave se guarda cifrada), para poder
/// volver a enrolar a la gente cuando Cronos ya no este. Cronos se lee en modo solo lectura. Primero compara el md5 de cada
/// plantilla y solo trae las nuevas o cambiadas. Nunca borra: si una plantilla desaparece de Cronos, la copia queda.
/// Una cara se verifica contra per_lenface (cantidad de valores); si no coincide, no se guarda.
/// </summary>
public sealed class ImportadorPlantillasCronos(AsistenciaContext db, IConfiguration config, Proteccion proteccion,
    ILogger<ImportadorPlantillasCronos> log)
{
    public const string Origen = "CRONOS";

    public async Task<ResultadoPlantillas> ImportarAsync(CancellationToken ct)
    {
        var cadena = new NpgsqlConnectionStringBuilder(config.GetConnectionString("CronosLectura")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:CronosLectura."))
        {
            Options = "-c default_transaction_read_only=on",
        };
        await using var cronos = new NpgsqlConnection(cadena.ConnectionString);
        await cronos.OpenAsync(ct);

        var empleados = await db.Empleados.Where(e => e.CronosIdPersona != null)
            .ToDictionaryAsync(e => (long)e.CronosIdPersona!.Value, e => e.Id, ct);
        var existentes = await db.PlantillasBiometricas.ToDictionaryAsync(p => (p.EmpleadoId, p.Tipo, p.Indice), ct);

        // 1. Que cambio: solo el md5 de cada plantilla (las caras pesan ~75 KB de texto cada una).
        var pendientes = new List<(long Persona, string Tipo, int Indice, string Hash, int? Largo)>();
        int enCronos = 0, sinEmpleado = 0;
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT idpersona, 'CARA', 0, md5(per_tmpface), per_lenface FROM personas
            WHERE per_tipo_persona = 0 AND coalesce(per_tmpface, '') <> ''
            UNION ALL
            SELECT idpersona, 'TARJETA', 0, md5(per_tarjeta::text), NULL FROM personas
            WHERE per_tipo_persona = 0 AND per_tarjeta > 0
            UNION ALL
            SELECT idpersona, 'HUELLA', CASE WHEN hue_dedo ~ '^[0-9]$' THEN hue_dedo::int ELSE 0 END, md5(hue_tmp), NULL FROM huellas
            WHERE coalesce(hue_tmp, '') <> ''
            """, cronos))
        await using (var rd = await cmd.ExecuteReaderAsync(ct))
            while (await rd.ReadAsync(ct))
            {
                enCronos++;
                long persona = rd.GetInt64(0);
                if (!empleados.TryGetValue(persona, out var empleadoId)) { sinEmpleado++; continue; }
                var clave = (empleadoId, rd.GetString(1), rd.GetInt32(2));
                var hash = rd.GetString(3);
                if (existentes.TryGetValue(clave, out var actual) && actual.HashOrigen == hash) continue;
                // Tarjeta cambiada o quitada desde Asis, o cara/huella copiada de un reloj (mas nueva que la de Cronos): manda Asis.
                if (actual != null && actual.Origen != Origen) continue;
                pendientes.Add((persona, clave.Item2, clave.Item3, hash, rd.IsDBNull(4) ? null : rd.GetInt32(4)));
            }

        // 2. Traer el texto de las que cambiaron.
        int nuevas = 0, actualizadas = 0, invalidas = 0;
        var ahora = DateTime.UtcNow;
        foreach (var grupo in pendientes.GroupBy(p => p.Tipo))
        {
            var porClave = grupo.ToDictionary(p => (p.Persona, p.Indice));
            var sql = grupo.Key switch
            {
                TipoPlantilla.Cara => "SELECT idpersona, 0, per_tmpface FROM personas WHERE idpersona = ANY(@ids)",
                TipoPlantilla.Tarjeta => "SELECT idpersona, 0, per_tarjeta::text FROM personas WHERE idpersona = ANY(@ids)",
                _ => "SELECT idpersona, CASE WHEN hue_dedo ~ '^[0-9]$' THEN hue_dedo::int ELSE 0 END, hue_tmp FROM huellas WHERE idpersona = ANY(@ids)",
            };
            await using var cmd = new NpgsqlCommand(sql, cronos);
            cmd.Parameters.AddWithValue("ids", porClave.Keys.Select(k => k.Persona).Distinct().ToArray());
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct))
            {
                if (!porClave.TryGetValue((rd.GetInt64(0), rd.GetInt32(1)), out var p) || rd.IsDBNull(2)) continue;
                var valores = PlantillaTexto.Valores(rd.GetString(2));
                if (valores == null || (p.Largo is int largo && valores.Length != largo))
                {
                    invalidas++;
                    log.LogWarning("Plantilla {Tipo} de la persona {Persona} de Cronos con formato inesperado: no se copia.", p.Tipo, p.Persona);
                    continue;
                }
                var empleadoId = empleados[p.Persona];
                if (existentes.TryGetValue((empleadoId, p.Tipo, p.Indice), out var actual))
                {
                    actual.Datos = PlantillaTexto.ABytes(valores);
                    actual.Origen = Origen;
                    actual.HashOrigen = p.Hash;
                    actual.ActualizadoEn = ahora;
                    actualizadas++;
                }
                else
                {
                    db.PlantillasBiometricas.Add(new PlantillaBiometrica
                    {
                        EmpleadoId = empleadoId, Tipo = p.Tipo, Indice = p.Indice, Datos = PlantillaTexto.ABytes(valores),
                        Origen = Origen, HashOrigen = p.Hash, CreadoEn = ahora, ActualizadoEn = ahora,
                    });
                    nuevas++;
                }
            }
        }
        // 3. Claves (PIN): son cortas, se traen todas y se comparan descifradas (un md5 de un numero corto se adivina).
        await using (var cmd = new NpgsqlCommand(
            "SELECT idpersona, trim(per_clave_reloj) FROM personas WHERE per_tipo_persona = 0 AND coalesce(trim(per_clave_reloj), '') <> ''", cronos))
        await using (var rd = await cmd.ExecuteReaderAsync(ct))
            while (await rd.ReadAsync(ct))
            {
                var clave = rd.GetString(1);
                if (clave.All(c => c == '0')) continue; // sin clave
                enCronos++;
                if (!empleados.TryGetValue(rd.GetInt64(0), out var empleadoId)) { sinEmpleado++; continue; }
                if (!clave.All(char.IsAsciiDigit) || clave.Length > 10) { invalidas++; continue; }
                if (existentes.TryGetValue((empleadoId, TipoPlantilla.Clave, 0), out var actual))
                {
                    if (actual.Origen != Origen) continue; // leida de un reloj: manda el reloj
                    if (proteccion.Descifrar(System.Text.Encoding.UTF8.GetString(actual.Datos)) == clave) continue;
                    actual.Datos = System.Text.Encoding.UTF8.GetBytes(proteccion.Cifrar(clave));
                    actual.ActualizadoEn = ahora;
                    actualizadas++;
                }
                else
                {
                    db.PlantillasBiometricas.Add(new PlantillaBiometrica
                    {
                        EmpleadoId = empleadoId, Tipo = TipoPlantilla.Clave, Indice = 0,
                        Datos = System.Text.Encoding.UTF8.GetBytes(proteccion.Cifrar(clave)), Origen = Origen, CreadoEn = ahora, ActualizadoEn = ahora,
                    });
                    nuevas++;
                }
            }

        await db.SaveChangesAsync(ct);
        return new ResultadoPlantillas(enCronos, nuevas, actualizadas, sinEmpleado, invalidas);
    }
}
