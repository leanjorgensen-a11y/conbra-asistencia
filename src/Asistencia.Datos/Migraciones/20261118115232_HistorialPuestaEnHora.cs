using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HistorialPuestaEnHora : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "puesta_en_hora_motivo",
                table: "relojes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reloj_ajustes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    motivo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    desfase_segundos = table.Column<int>(type: "integer", nullable: true),
                    ok = table.Column<bool>(type: "boolean", nullable: false),
                    resultado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_ajustes", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_ajustes_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reloj_ajustes_reloj_id_en",
                table: "reloj_ajustes",
                columns: new[] { "reloj_id", "en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reloj_ajustes");

            migrationBuilder.DropColumn(
                name: "puesta_en_hora_motivo",
                table: "relojes");
        }
    }
}
