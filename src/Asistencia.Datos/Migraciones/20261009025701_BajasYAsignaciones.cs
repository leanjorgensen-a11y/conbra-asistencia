using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class BajasYAsignaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "optativa",
                table: "jornadas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "activo_desde_panel",
                table: "empleados",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "estado_cambiado_en",
                table: "empleados",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estado_cambiado_por",
                table: "empleados",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_baja",
                table: "empleados",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "creado_en",
                table: "empleado_horarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observacion",
                table: "empleado_horarios",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "usuario",
                table: "empleado_horarios",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "optativa",
                table: "jornadas");

            migrationBuilder.DropColumn(
                name: "activo_desde_panel",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "estado_cambiado_en",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "estado_cambiado_por",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "motivo_baja",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "creado_en",
                table: "empleado_horarios");

            migrationBuilder.DropColumn(
                name: "observacion",
                table: "empleado_horarios");

            migrationBuilder.DropColumn(
                name: "usuario",
                table: "empleado_horarios");
        }
    }
}
