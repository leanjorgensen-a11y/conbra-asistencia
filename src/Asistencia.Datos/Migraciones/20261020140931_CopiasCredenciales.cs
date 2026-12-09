using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class CopiasCredenciales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "lista_nueva_aceptada",
                table: "relojes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "lista_rechazada",
                table: "relojes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "respaldo_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "respaldo_resultado",
                table: "relojes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reloj_copias",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    numero_reloj = table.Column<int>(type: "integer", nullable: false),
                    respaldo = table.Column<int>(type: "integer", nullable: false),
                    motivo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pedido_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    pedido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    intento_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    hecha_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    resultado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    cancelado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_copias", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_copias_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reloj_copias_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reloj_copias_empleado_id",
                table: "reloj_copias",
                column: "empleado_id");

            migrationBuilder.CreateIndex(
                name: "ix_reloj_copias_reloj_id_hecha_en",
                table: "reloj_copias",
                columns: new[] { "reloj_id", "hecha_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reloj_copias");

            migrationBuilder.DropColumn(
                name: "lista_nueva_aceptada",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "lista_rechazada",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "respaldo_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "respaldo_resultado",
                table: "relojes");
        }
    }
}
