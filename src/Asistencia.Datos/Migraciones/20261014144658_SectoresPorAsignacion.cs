using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class SectoresPorAsignacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "asignacion_id",
                table: "secciones",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "otros_nombres",
                table: "secciones",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_secciones_asignacion_id",
                table: "secciones",
                column: "asignacion_id");

            migrationBuilder.AddForeignKey(
                name: "fk_secciones_asignaciones_asignacion_id",
                table: "secciones",
                column: "asignacion_id",
                principalTable: "asignaciones",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_secciones_asignaciones_asignacion_id",
                table: "secciones");

            migrationBuilder.DropIndex(
                name: "ix_secciones_asignacion_id",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "asignacion_id",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "otros_nombres",
                table: "secciones");
        }
    }
}
