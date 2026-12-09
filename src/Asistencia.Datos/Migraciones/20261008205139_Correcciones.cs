using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Correcciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fichadas_ajustes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    tipo = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    fecha_hora = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    origen = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    origen_id = table.Column<long>(type: "bigint", nullable: true),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    usuario = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    anulado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    anulado_por = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    anulado_motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fichadas_ajustes", x => x.id);
                    table.CheckConstraint("ck_fichadas_ajustes_motivo", "length(trim(motivo)) > 0");
                    table.CheckConstraint("ck_fichadas_ajustes_tipo", "(tipo = 'ALTA' AND fecha_hora IS NOT NULL AND origen IS NULL AND origen_id IS NULL) OR (tipo = 'BAJA' AND fecha_hora IS NULL AND origen IN ('RELOJ','CRONOS','AJUSTE') AND origen_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_fichadas_ajustes_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "novedades_horarias",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    hasta = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    justificacion_id = table.Column<int>(type: "integer", nullable: false),
                    observacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    usuario = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    anulada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    anulada_por = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_novedades_horarias", x => x.id);
                    table.CheckConstraint("ck_novedades_horarias_rango", "hasta > desde");
                    table.ForeignKey(
                        name: "fk_novedades_horarias_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_novedades_horarias_justificaciones_justificacion_id",
                        column: x => x.justificacion_id,
                        principalTable: "justificaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_ajustes_empleado_id_fecha_hora",
                table: "fichadas_ajustes",
                columns: new[] { "empleado_id", "fecha_hora" });

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_ajustes_origen_origen_id",
                table: "fichadas_ajustes",
                columns: new[] { "origen", "origen_id" });

            migrationBuilder.CreateIndex(
                name: "ix_novedades_horarias_empleado_id_desde",
                table: "novedades_horarias",
                columns: new[] { "empleado_id", "desde" });

            migrationBuilder.CreateIndex(
                name: "ix_novedades_horarias_justificacion_id",
                table: "novedades_horarias",
                column: "justificacion_id");

            // Fichadas que valen para el calculo: las unificadas (reloj + Cronos) que no fueron
            // dadas de baja, mas las altas manuales vigentes. Solo las que tienen empleado.
            migrationBuilder.Sql("""
                CREATE VIEW v_fichadas_efectivas AS
                SELECT u.origen, u.origen_id, u.reloj_id, u.empleado_id, u.fecha_hora, u.evento
                FROM v_fichadas_unificadas u
                WHERE u.empleado_id IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM fichadas_ajustes b
                      WHERE b.tipo = 'BAJA' AND b.anulado_en IS NULL
                        AND b.origen = u.origen AND b.origen_id = u.origen_id)
                UNION ALL
                SELECT 'AJUSTE', a.id, NULL, a.empleado_id, a.fecha_hora, NULL
                FROM fichadas_ajustes a
                WHERE a.tipo = 'ALTA' AND a.anulado_en IS NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM fichadas_ajustes b
                      WHERE b.tipo = 'BAJA' AND b.anulado_en IS NULL
                        AND b.origen = 'AJUSTE' AND b.origen_id = a.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_fichadas_efectivas;");
            migrationBuilder.DropTable(
                name: "fichadas_ajustes");

            migrationBuilder.DropTable(
                name: "novedades_horarias");
        }
    }
}
