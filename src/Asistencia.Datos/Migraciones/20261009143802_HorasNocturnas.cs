using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HorasNocturnas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "nocturnas",
                table: "horarios",
                type: "character varying(1)",
                maxLength: 1,
                nullable: false,
                defaultValue: "G");

            migrationBuilder.AddColumn<int>(
                name: "nocturnas_desde",
                table: "horarios",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "nocturnas_hasta",
                table: "horarios",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "nocturnas",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "nocturnas_desde",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "nocturnas_hasta",
                table: "horarios");
        }
    }
}
