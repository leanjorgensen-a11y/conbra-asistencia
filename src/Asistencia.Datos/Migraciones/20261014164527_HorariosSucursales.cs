using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HorariosSucursales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ficha_desde",
                table: "secciones",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "horario_id",
                table: "secciones",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sabado_ingles",
                table: "secciones",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "modo_sabado",
                table: "horarios",
                type: "character varying(1)",
                maxLength: 1,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                table: "horarios",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_secciones_horario_id",
                table: "secciones",
                column: "horario_id");

            migrationBuilder.AddForeignKey(
                name: "fk_secciones_horarios_horario_id",
                table: "secciones",
                column: "horario_id",
                principalTable: "horarios",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_secciones_horarios_horario_id",
                table: "secciones");

            migrationBuilder.DropIndex(
                name: "ix_secciones_horario_id",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "ficha_desde",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "horario_id",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "sabado_ingles",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "modo_sabado",
                table: "horarios");

            migrationBuilder.DropColumn(
                name: "observaciones",
                table: "horarios");
        }
    }
}
