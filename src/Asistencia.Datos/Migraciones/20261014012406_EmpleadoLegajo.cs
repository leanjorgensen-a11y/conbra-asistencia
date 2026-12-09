using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EmpleadoLegajo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_postal",
                table: "empleados",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contacto_emergencia",
                table: "empleados",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "domicilio",
                table: "empleados",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estado_civil",
                table: "empleados",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_nacimiento",
                table: "empleados",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "localidad",
                table: "empleados",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mail",
                table: "empleados",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nacionalidad",
                table: "empleados",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_legajo",
                table: "empleados",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "obra_social",
                table: "empleados",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provincia",
                table: "empleados",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "puesto",
                table: "empleados",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sexo",
                table: "empleados",
                type: "character varying(1)",
                maxLength: 1,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefono",
                table: "empleados",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefono_emergencia",
                table: "empleados",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "codigo_postal",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "contacto_emergencia",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "domicilio",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "estado_civil",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "fecha_nacimiento",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "localidad",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "mail",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "nacionalidad",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "notas_legajo",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "obra_social",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "provincia",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "puesto",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "sexo",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "telefono",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "telefono_emergencia",
                table: "empleados");
        }
    }
}
