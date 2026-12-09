using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HistorialAsignacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "asignacion_id",
                table: "relojes",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "empleado_asignaciones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    asignacion_id = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    observacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empleado_asignaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_empleado_asignaciones_asignaciones_asignacion_id",
                        column: x => x.asignacion_id,
                        principalTable: "asignaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_empleado_asignaciones_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_relojes_asignacion_id",
                table: "relojes",
                column: "asignacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_empleado_asignaciones_asignacion_id",
                table: "empleado_asignaciones",
                column: "asignacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_empleado_asignaciones_empleado_id_desde",
                table: "empleado_asignaciones",
                columns: new[] { "empleado_id", "desde" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_relojes_asignaciones_asignacion_id",
                table: "relojes",
                column: "asignacion_id",
                principalTable: "asignaciones",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // Historial: a cada persona con asignacion se le abre un periodo "desde siempre" (vale para todo su pasado).
            migrationBuilder.Sql("""
                INSERT INTO empleado_asignaciones (empleado_id, asignacion_id, desde, creado_en, observacion)
                SELECT id, asignacion_id, DATE '1900-01-01', now(), 'Asignación que tenía al crear el historial'
                FROM empleados WHERE asignacion_id IS NOT NULL;
                """);
            // Los relojes HF19N son de la planta: Central.
            migrationBuilder.Sql("""
                UPDATE relojes SET asignacion_id = (SELECT min(id) FROM asignaciones WHERE lower(nombre) = 'central')
                WHERE tipo = 'HF19N';
                """);
            // Una fichada es de quien tiene ese numero y, en esa fecha, estaba en la asignacion del reloj
            // (si el reloj no tiene asignacion o la persona no tiene historial, alcanza con el numero, como antes).
            migrationBuilder.Sql("""
                CREATE OR REPLACE VIEW v_fichadas_unificadas AS
                SELECT 'RELOJ'::text AS origen, f.id AS origen_id, f.reloj_id, f.usuario_id_raw AS numero_reloj,
                       f.fecha_hora, f.fecha_hora::date AS fecha, f.modo_verificacion_raw AS evento,
                       e.id AS empleado_id
                FROM fichadas_originales f
                LEFT JOIN empleados e ON e.numero_reloj = f.usuario_id_raw
                     AND (NOT EXISTS (SELECT 1 FROM relojes r WHERE r.id = f.reloj_id AND r.asignacion_id IS NOT NULL)
                          OR NOT EXISTS (SELECT 1 FROM empleado_asignaciones a WHERE a.empleado_id = e.id)
                          OR EXISTS (SELECT 1 FROM empleado_asignaciones a JOIN relojes r ON r.id = f.reloj_id
                                     WHERE a.empleado_id = e.id AND a.asignacion_id = r.asignacion_id
                                       AND f.fecha_hora::date >= a.desde AND (a.hasta IS NULL OR f.fecha_hora::date <= a.hasta)))
                UNION ALL
                SELECT 'CRONOS', c.cronos_id, c.reloj_id, c.numero_reloj,
                       c.fecha_hora, c.fecha_hora::date, c.evento, e.id
                FROM fichadas_cronos c
                LEFT JOIN empleados e ON e.numero_reloj = c.numero_reloj
                     AND (NOT EXISTS (SELECT 1 FROM relojes r WHERE r.id = c.reloj_id AND r.asignacion_id IS NOT NULL)
                          OR NOT EXISTS (SELECT 1 FROM empleado_asignaciones a WHERE a.empleado_id = e.id)
                          OR EXISTS (SELECT 1 FROM empleado_asignaciones a JOIN relojes r ON r.id = c.reloj_id
                                     WHERE a.empleado_id = e.id AND a.asignacion_id = r.asignacion_id
                                       AND c.fecha_hora::date >= a.desde AND (a.hasta IS NULL OR c.fecha_hora::date <= a.hasta)))
                WHERE NOT c.borrada_en_cronos
                  AND NOT EXISTS (
                      SELECT 1 FROM fichadas_originales f
                      WHERE f.reloj_id = c.reloj_id
                        AND f.usuario_id_raw = c.numero_reloj
                        AND f.fecha_hora >= c.fecha_hora
                        AND f.fecha_hora < c.fecha_hora + interval '1 minute');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE VIEW v_fichadas_unificadas AS
                SELECT 'RELOJ'::text AS origen, f.id AS origen_id, f.reloj_id, f.usuario_id_raw AS numero_reloj,
                       f.fecha_hora, f.fecha_hora::date AS fecha, f.modo_verificacion_raw AS evento,
                       e.id AS empleado_id
                FROM fichadas_originales f
                LEFT JOIN empleados e ON e.numero_reloj = f.usuario_id_raw
                UNION ALL
                SELECT 'CRONOS', c.cronos_id, c.reloj_id, c.numero_reloj,
                       c.fecha_hora, c.fecha_hora::date, c.evento, e.id
                FROM fichadas_cronos c
                LEFT JOIN empleados e ON e.numero_reloj = c.numero_reloj
                WHERE NOT c.borrada_en_cronos
                  AND NOT EXISTS (
                      SELECT 1 FROM fichadas_originales f
                      WHERE f.reloj_id = c.reloj_id
                        AND f.usuario_id_raw = c.numero_reloj
                        AND f.fecha_hora >= c.fecha_hora
                        AND f.fecha_hora < c.fecha_hora + interval '1 minute');
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_relojes_asignaciones_asignacion_id",
                table: "relojes");

            migrationBuilder.DropTable(
                name: "empleado_asignaciones");

            migrationBuilder.DropIndex(
                name: "ix_relojes_asignacion_id",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "asignacion_id",
                table: "relojes");
        }
    }
}
