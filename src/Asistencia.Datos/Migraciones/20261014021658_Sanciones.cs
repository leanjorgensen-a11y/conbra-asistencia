using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Sanciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sanciones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    texto = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                    dias = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: true),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    novedad_id = table.Column<int>(type: "integer", nullable: true),
                    cargado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cargado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    anulada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    anulada_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    anulada_motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sanciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_sanciones_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sanciones_novedades_novedad_id",
                        column: x => x.novedad_id,
                        principalTable: "novedades",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "sancion_documentos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    sancion_id = table.Column<int>(type: "integer", nullable: false),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tipo_contenido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    subido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    subido_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sancion_documentos", x => x.id);
                    table.ForeignKey(
                        name: "fk_sancion_documentos_sanciones_sancion_id",
                        column: x => x.sancion_id,
                        principalTable: "sanciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sancion_documentos_sancion_id",
                table: "sancion_documentos",
                column: "sancion_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sanciones_empleado_id",
                table: "sanciones",
                column: "empleado_id");

            migrationBuilder.CreateIndex(
                name: "ix_sanciones_novedad_id",
                table: "sanciones",
                column: "novedad_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sancion_documentos");

            migrationBuilder.DropTable(
                name: "sanciones");
        }
    }
}
