using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class FichadasCronos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "cronos_id",
                table: "relojes",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "fichadas_cronos",
                columns: table => new
                {
                    cronos_id = table.Column<long>(type: "bigint", nullable: false),
                    reloj_id = table.Column<int>(type: "integer", nullable: true),
                    numero_reloj = table.Column<int>(type: "integer", nullable: false),
                    cronos_id_persona = table.Column<int>(type: "integer", nullable: true),
                    fecha_hora = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    evento = table.Column<int>(type: "integer", nullable: true),
                    borrada_en_cronos = table.Column<bool>(type: "boolean", nullable: false),
                    importada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    actualizada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fichadas_cronos", x => x.cronos_id);
                    table.ForeignKey(
                        name: "fk_fichadas_cronos_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_relojes_cronos_id",
                table: "relojes",
                column: "cronos_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_cronos_numero_reloj_fecha_hora",
                table: "fichadas_cronos",
                columns: new[] { "numero_reloj", "fecha_hora" });

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_cronos_reloj_id_fecha_hora",
                table: "fichadas_cronos",
                columns: new[] { "reloj_id", "fecha_hora" });

            // Fichadas para el calculo: las del reloj (fichadas_originales) mas el historial de Cronos
            // que el reloj no tiene. Una fichada de Cronos se considera la misma que una del reloj si
            // coinciden reloj, numero y minuto (Cronos no guarda segundos).
            migrationBuilder.Sql("""
                CREATE VIEW v_fichadas_unificadas AS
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_fichadas_unificadas;");
            migrationBuilder.DropTable(
                name: "fichadas_cronos");

            migrationBuilder.DropIndex(
                name: "ix_relojes_cronos_id",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "cronos_id",
                table: "relojes");
        }
    }
}
