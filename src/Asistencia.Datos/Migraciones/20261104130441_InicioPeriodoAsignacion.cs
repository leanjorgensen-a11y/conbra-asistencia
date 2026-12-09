using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class InicioPeriodoAsignacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "inicio_periodo",
                table: "asignaciones",
                type: "integer",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "asignaciones",
                keyColumn: "id",
                keyValue: 1,
                column: "inicio_periodo",
                value: null);

            migrationBuilder.UpdateData(
                table: "asignaciones",
                keyColumn: "id",
                keyValue: 2,
                column: "inicio_periodo",
                value: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "inicio_periodo",
                table: "asignaciones");
        }
    }
}
