using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Vacaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_reconocida",
                table: "empleados",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vacacion_periodos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    tipo = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: true),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    dias_habiles = table.Column<int>(type: "integer", nullable: false),
                    observacion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    numero_recibo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    novedad_id = table.Column<int>(type: "integer", nullable: true),
                    cargado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cargado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    anulado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    anulado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    origen_bragatex_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vacacion_periodos", x => x.id);
                    table.ForeignKey(
                        name: "fk_vacacion_periodos_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_vacacion_periodos_novedades_novedad_id",
                        column: x => x.novedad_id,
                        principalTable: "novedades",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "vacacion_saldos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    anio = table.Column<int>(type: "integer", nullable: false),
                    dias_generados = table.Column<int>(type: "integer", nullable: false),
                    antiguedad_anios = table.Column<int>(type: "integer", nullable: false),
                    tipo_calculo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fecha_acreditacion = table.Column<DateOnly>(type: "date", nullable: false),
                    calculado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dias_ajustado = table.Column<int>(type: "integer", nullable: true),
                    ajustado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ajustado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vacacion_saldos", x => x.id);
                    table.ForeignKey(
                        name: "fk_vacacion_saldos_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vacacion_imputaciones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    periodo_id = table.Column<int>(type: "integer", nullable: false),
                    anio = table.Column<int>(type: "integer", nullable: false),
                    dias = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vacacion_imputaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_vacacion_imputaciones_vacacion_periodos_periodo_id",
                        column: x => x.periodo_id,
                        principalTable: "vacacion_periodos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vacacion_recibos",
                columns: table => new
                {
                    periodo_id = table.Column<int>(type: "integer", nullable: false),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tipo_contenido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    subido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    subido_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vacacion_recibos", x => x.periodo_id);
                    table.ForeignKey(
                        name: "fk_vacacion_recibos_vacacion_periodos_periodo_id",
                        column: x => x.periodo_id,
                        principalTable: "vacacion_periodos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vacacion_imputaciones_periodo_id",
                table: "vacacion_imputaciones",
                column: "periodo_id");

            migrationBuilder.CreateIndex(
                name: "ix_vacacion_periodos_empleado_id",
                table: "vacacion_periodos",
                column: "empleado_id");

            migrationBuilder.CreateIndex(
                name: "ix_vacacion_periodos_novedad_id",
                table: "vacacion_periodos",
                column: "novedad_id");

            migrationBuilder.CreateIndex(
                name: "ix_vacacion_periodos_numero_recibo",
                table: "vacacion_periodos",
                column: "numero_recibo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vacacion_periodos_origen_bragatex_id",
                table: "vacacion_periodos",
                column: "origen_bragatex_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vacacion_saldos_empleado_id_anio",
                table: "vacacion_saldos",
                columns: new[] { "empleado_id", "anio" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vacacion_imputaciones");

            migrationBuilder.DropTable(
                name: "vacacion_recibos");

            migrationBuilder.DropTable(
                name: "vacacion_saldos");

            migrationBuilder.DropTable(
                name: "vacacion_periodos");

            migrationBuilder.DropColumn(
                name: "fecha_reconocida",
                table: "empleados");
        }
    }
}
