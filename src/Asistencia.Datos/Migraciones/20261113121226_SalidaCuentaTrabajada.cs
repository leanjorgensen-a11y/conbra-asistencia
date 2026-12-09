using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class SalidaCuentaTrabajada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "salida_cuenta_trabajada",
                table: "justificaciones",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Pedido del usuario (13/11/2026): la salida al laboratorio y a la consulta medica cuenta como trabajada.
            migrationBuilder.Sql("UPDATE justificaciones SET salida_cuenta_trabajada = true WHERE codigo IN ('LAB', 'CONS');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "salida_cuenta_trabajada",
                table: "justificaciones");
        }
    }
}
