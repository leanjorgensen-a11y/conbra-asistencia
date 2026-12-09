using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EnrolamientoRelojes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "empleado_relojes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    pedido_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    pedido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    enrolado_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    marcado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empleado_relojes", x => x.id);
                    table.ForeignKey(
                        name: "fk_empleado_relojes_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_empleado_relojes_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_empleado_relojes_empleado_id_reloj_id",
                table: "empleado_relojes",
                columns: new[] { "empleado_id", "reloj_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_empleado_relojes_reloj_id",
                table: "empleado_relojes",
                column: "reloj_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "empleado_relojes");
        }
    }
}
