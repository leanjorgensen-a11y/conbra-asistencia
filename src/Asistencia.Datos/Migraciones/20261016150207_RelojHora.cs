using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class RelojHora : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "desfase_leido_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "desfase_segundos",
                table: "relojes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "puesta_en_hora_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "puesta_en_hora_pedida",
                table: "relojes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "puesta_en_hora_resultado",
                table: "relojes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "desfase_leido_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "desfase_segundos",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "puesta_en_hora_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "puesta_en_hora_pedida",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "puesta_en_hora_resultado",
                table: "relojes");
        }
    }
}
