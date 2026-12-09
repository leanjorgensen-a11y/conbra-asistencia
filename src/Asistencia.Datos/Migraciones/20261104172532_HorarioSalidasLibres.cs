using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HorarioSalidasLibres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "salidas_libres",
                table: "horarios",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Pedido del usuario el 04/11/2026: en los locales la mayoria corta al mediodia; sus horarios aceptan las salidas.
            migrationBuilder.Sql("""
                UPDATE horarios SET salidas_libres = true
                WHERE asignacion_id IN (SELECT id FROM asignaciones WHERE nombre = 'Sucursales');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "salidas_libres",
                table: "horarios");
        }
    }
}
