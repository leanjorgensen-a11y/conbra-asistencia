using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EmpleadoFoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "foto_actualizada",
                table: "empleados",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "empleado_fotos",
                columns: table => new
                {
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empleado_fotos", x => x.empleado_id);
                    table.ForeignKey(
                        name: "fk_empleado_fotos_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "empleado_fotos");

            migrationBuilder.DropColumn(
                name: "foto_actualizada",
                table: "empleados");
        }
    }
}
