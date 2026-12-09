using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class AccesoRelojes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "pin_admin_cifrado",
                table: "relojes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "pin_admin_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reloj_accesos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    pin_cifrado = table.Column<string>(type: "text", nullable: true),
                    pedido_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    pedido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    abierto_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    vence_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    cierre_pedido_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    cerrado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cerrado_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    intento_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    resultado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_accesos", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_accesos_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reloj_accesos_estado",
                table: "reloj_accesos",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "ix_reloj_accesos_reloj_id_pedido_en",
                table: "reloj_accesos",
                columns: new[] { "reloj_id", "pedido_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reloj_accesos");

            migrationBuilder.DropColumn(
                name: "pin_admin_cifrado",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "pin_admin_en",
                table: "relojes");
        }
    }
}
