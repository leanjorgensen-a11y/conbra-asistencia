using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EnroladoAdministrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "administrador",
                table: "reloj_enrolados",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Que el conector vuelva a leer la lista de cada reloj (ahora con quien es administrador) antes de aplicar la regla.
            migrationBuilder.Sql("UPDATE relojes SET usuarios_leidos_en = NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "administrador",
                table: "reloj_enrolados");
        }
    }
}
