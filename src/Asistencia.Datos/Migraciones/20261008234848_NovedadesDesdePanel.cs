using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class NovedadesDesdePanel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "anulada_en",
                table: "novedades",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "anulada_por",
                table: "novedades",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "creado_en",
                table: "novedades",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observacion",
                table: "novedades",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "usuario",
                table: "novedades",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "anulada_en",
                table: "novedades");

            migrationBuilder.DropColumn(
                name: "anulada_por",
                table: "novedades");

            migrationBuilder.DropColumn(
                name: "creado_en",
                table: "novedades");

            migrationBuilder.DropColumn(
                name: "observacion",
                table: "novedades");

            migrationBuilder.DropColumn(
                name: "usuario",
                table: "novedades");
        }
    }
}
