using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class TarjetasReloj : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reloj_tarjetas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    numero_reloj = table.Column<int>(type: "integer", nullable: false),
                    tarjeta = table.Column<long>(type: "bigint", nullable: false),
                    pedido_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    pedido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    intento_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    grabada_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    anterior = table.Column<long>(type: "bigint", nullable: true),
                    resultado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    cancelado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reloj_tarjetas", x => x.id);
                    table.ForeignKey(
                        name: "fk_reloj_tarjetas_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reloj_tarjetas_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reloj_tarjetas_empleado_id",
                table: "reloj_tarjetas",
                column: "empleado_id");

            migrationBuilder.CreateIndex(
                name: "ix_reloj_tarjetas_reloj_id_grabada_en",
                table: "reloj_tarjetas",
                columns: new[] { "reloj_id", "grabada_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reloj_tarjetas");
        }
    }
}
