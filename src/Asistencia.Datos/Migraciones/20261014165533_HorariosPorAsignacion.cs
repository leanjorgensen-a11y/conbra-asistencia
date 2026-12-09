using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HorariosPorAsignacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "asignacion_id",
                table: "horarios",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_horarios_asignacion_id",
                table: "horarios",
                column: "asignacion_id");

            migrationBuilder.AddForeignKey(
                name: "fk_horarios_asignaciones_asignacion_id",
                table: "horarios",
                column: "asignacion_id",
                principalTable: "asignaciones",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_horarios_asignaciones_asignacion_id",
                table: "horarios");

            migrationBuilder.DropIndex(
                name: "ix_horarios_asignacion_id",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "asignacion_id",
                table: "horarios");
        }
    }
}
