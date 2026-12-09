using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EmpleadoNoFicha : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "no_ficha",
                table: "empleados",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "no_ficha",
                table: "empleados");
        }
    }
}
