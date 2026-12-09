using System.Security.Cryptography;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Asistencia.Datos.Carga;

public sealed record ResultadoImportacion(long? ImportacionId, bool YaImportado, int FilasLeidas, int FilasNuevas,
    int FilasExistentes, int FilasRechazadas);

/// <summary>
/// Importa un CSV de LectorHF19N en fichadas_originales.
/// Idempotente: un archivo ya importado se omite (SHA-256) y cada fichada se inserta una sola vez
/// aunque aparezca en varias descargas (ON CONFLICT sobre la clave natural).
/// </summary>
public sealed class ImportadorFichadas(AsistenciaContext db)
{
    public async Task<ResultadoImportacion> ImportarAsync(string ruta, CancellationToken ct = default)
    {
        byte[] bytes = await File.ReadAllBytesAsync(ruta, ct);
        string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));

        var previa = await db.Importaciones.AsNoTracking()
            .FirstOrDefaultAsync(i => i.ArchivoSha256 == sha && i.Estado == EstadoImportacion.Ok, ct);
        if (previa != null)
            return new ResultadoImportacion(previa.Id, true, previa.FilasLeidas, 0, 0, 0);

        var importacion = new Importacion
        {
            ArchivoNombre = Path.GetFileName(ruta),
            ArchivoSha256 = sha,
            Estado = EstadoImportacion.EnCurso,
            IniciadaEn = DateTime.UtcNow,
        };
        db.Importaciones.Add(importacion);
        await db.SaveChangesAsync(ct);

        try
        {
            var contenido = LectorCsvFichadas.Leer(new MemoryStream(bytes));
            var resultado = await CargarAsync(importacion, contenido, ct);
            return resultado;
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            await db.Importaciones.Where(i => i.Id == importacion.Id).ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Estado, EstadoImportacion.Error)
                .SetProperty(i => i.Mensaje, ex.Message)
                .SetProperty(i => i.FinalizadaEn, DateTime.UtcNow), CancellationToken.None);
            throw;
        }
    }

    private async Task<ResultadoImportacion> CargarAsync(Importacion importacion, ContenidoCsv contenido,
        CancellationToken ct)
    {
        var relojes = contenido.Filas.Select(f => (f.Ip, f.Equipo)).Distinct().ToList();
        if (relojes.Count > 1)
            throw new InvalidDataException("El archivo mezcla mas de un reloj; se esperaba uno solo.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        Reloj? reloj = null;
        if (relojes.Count == 1)
            reloj = await ObtenerRelojAsync(relojes[0].Ip, relojes[0].Equipo, ct);

        var con = (NpgsqlConnection)db.Database.GetDbConnection();
        await using (var cmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE tmp_fichadas (
                usuario_id_raw integer, fecha_hora timestamp, modo_verificacion_raw integer,
                tmachine_raw integer, emachine_raw integer) ON COMMIT DROP
            """, con))
            await cmd.ExecuteNonQueryAsync(ct);

        await using (var copy = await con.BeginBinaryImportAsync(
            "COPY tmp_fichadas (usuario_id_raw, fecha_hora, modo_verificacion_raw, tmachine_raw, emachine_raw) FROM STDIN (FORMAT BINARY)", ct))
        {
            foreach (var f in contenido.Filas)
            {
                await copy.StartRowAsync(ct);
                await copy.WriteAsync(f.UsuarioIdRaw, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync(f.FechaHora, NpgsqlDbType.Timestamp, ct);
                await copy.WriteAsync(f.ModoVerificacionRaw, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync(f.TmachineRaw, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync(f.EmachineRaw, NpgsqlDbType.Integer, ct);
            }
            await copy.CompleteAsync(ct);
        }

        int nuevas = 0;
        if (reloj != null)
        {
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO fichadas_originales
                    (reloj_id, usuario_id_raw, fecha_hora, modo_verificacion_raw, tmachine_raw, emachine_raw, importacion_id)
                SELECT @reloj, usuario_id_raw, fecha_hora, modo_verificacion_raw, tmachine_raw, emachine_raw, @importacion
                FROM tmp_fichadas
                ORDER BY fecha_hora
                ON CONFLICT (reloj_id, usuario_id_raw, fecha_hora, modo_verificacion_raw) DO NOTHING
                """, con);
            insert.Parameters.AddWithValue("reloj", reloj.Id);
            insert.Parameters.AddWithValue("importacion", importacion.Id);
            nuevas = await insert.ExecuteNonQueryAsync(ct);
        }

        db.FichadasRechazadas.AddRange(contenido.Rechazadas.Select(r => new FichadaRechazada
        {
            ImportacionId = importacion.Id,
            NumeroLinea = r.NumeroLinea,
            Linea = r.Linea,
            Motivo = r.Motivo,
        }));

        importacion.RelojId = reloj?.Id;
        importacion.FilasLeidas = contenido.FilasLeidas;
        importacion.FilasNuevas = nuevas;
        importacion.FilasExistentes = contenido.Filas.Count - nuevas;
        importacion.FilasRechazadas = contenido.Rechazadas.Count;
        importacion.Estado = EstadoImportacion.Ok;
        importacion.FinalizadaEn = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ResultadoImportacion(importacion.Id, false, importacion.FilasLeidas, importacion.FilasNuevas,
            importacion.FilasExistentes, importacion.FilasRechazadas);
    }

    private async Task<Reloj> ObtenerRelojAsync(string ip, int equipo, CancellationToken ct)
    {
        // ON CONFLICT: la sincronizacion con Cronos puede estar creando el mismo reloj en paralelo.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO relojes (nombre, ip, numero_equipo, creado_en)
            VALUES ({$"Equipo {equipo} ({ip})"}, {ip}, {equipo}, now())
            ON CONFLICT (ip, numero_equipo) DO NOTHING
            """, ct);
        return await db.Relojes.SingleAsync(r => r.Ip == ip && r.NumeroEquipo == equipo, ct);
    }
}
