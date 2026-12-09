using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EstadoRedRelojes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ping_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ping_ms",
                table: "relojes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "responde",
                table: "relojes",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "responde_desde",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reloj_caidas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    hasta = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_caidas", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_caidas_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reloj_caidas_reloj_id_desde",
                table: "reloj_caidas",
                columns: new[] { "reloj_id", "desde" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reloj_caidas");

            migrationBuilder.DropColumn(
                name: "ping_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "ping_ms",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "responde",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "responde_desde",
                table: "relojes");
        }
    }
}
