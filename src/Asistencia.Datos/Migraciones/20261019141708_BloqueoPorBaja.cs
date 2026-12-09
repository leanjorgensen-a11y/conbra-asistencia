using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class BloqueoPorBaja : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "bloqueos_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bloqueos_resultado",
                table: "relojes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "usuarios_leidos_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "usuarios_resultado",
                table: "relojes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reloj_bloqueos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    numero_reloj = table.Column<int>(type: "integer", nullable: false),
                    bloqueado_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    resultado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_bloqueos", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_bloqueos_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reloj_enrolados",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    numero_reloj = table.Column<int>(type: "integer", nullable: false),
                    respaldos = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    leido_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_enrolados", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_enrolados_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reloj_bloqueos_reloj_id_numero_reloj",
                table: "reloj_bloqueos",
                columns: new[] { "reloj_id", "numero_reloj" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reloj_enrolados_reloj_id_numero_reloj",
                table: "reloj_enrolados",
                columns: new[] { "reloj_id", "numero_reloj" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reloj_bloqueos");

            migrationBuilder.DropTable(
                name: "reloj_enrolados");

            migrationBuilder.DropColumn(
                name: "bloqueos_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "bloqueos_resultado",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "usuarios_leidos_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "usuarios_resultado",
                table: "relojes");
        }
    }
}
