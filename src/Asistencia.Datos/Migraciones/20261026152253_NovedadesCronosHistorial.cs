using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class NovedadesCronosHistorial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "novedades_cronos_historial",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    cronos_novedad_id = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    accion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    usuario = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_novedades_cronos_historial", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_novedades_cronos_historial_cronos_novedad_id",
                table: "novedades_cronos_historial",
                column: "cronos_novedad_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "novedades_cronos_historial");
        }
    }
}
