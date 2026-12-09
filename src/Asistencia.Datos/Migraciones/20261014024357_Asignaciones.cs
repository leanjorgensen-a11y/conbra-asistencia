using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Asignaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "asignacion_id",
                table: "empleados",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "asignaciones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asignaciones", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "asignaciones",
                columns: new[] { "id", "activa", "nombre" },
                values: new object[,]
                {
                    { 1, true, "Central" },
                    { 2, true, "Locales" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_empleados_asignacion_id",
                table: "empleados",
                column: "asignacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_asignaciones_nombre",
                table: "asignaciones",
                column: "nombre",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_empleados_asignaciones_asignacion_id",
                table: "empleados",
                column: "asignacion_id",
                principalTable: "asignaciones",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            // Los datos iniciales llevan id fijo: la secuencia sigue desde ahi para las asignaciones nuevas.
            migrationBuilder.Sql("SELECT setval(pg_get_serial_sequence('asignaciones', 'id'), (SELECT max(id) FROM asignaciones));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_empleados_asignaciones_asignacion_id",
                table: "empleados");

            migrationBuilder.DropTable(
                name: "asignaciones");

            migrationBuilder.DropIndex(
                name: "ix_empleados_asignacion_id",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "asignacion_id",
                table: "empleados");
        }
    }
}
