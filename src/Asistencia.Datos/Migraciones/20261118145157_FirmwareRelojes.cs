using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class FirmwareRelojes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "firmware",
                table: "relojes",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "firmware_leido_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "modelo",
                table: "relojes",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo_flag",
                table: "relojes",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "firmware",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "firmware_leido_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "modelo",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "tipo_flag",
                table: "relojes");
        }
    }
}
