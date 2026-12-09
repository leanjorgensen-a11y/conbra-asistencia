using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class UsuarioAsignaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "usuario_asignaciones",
                schema: "seguridad",
                columns: table => new
                {
                    usuario_id = table.Column<string>(type: "text", nullable: false),
                    asignacion_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario_asignaciones", x => new { x.usuario_id, x.asignacion_id });
                    table.ForeignKey(
                        name: "fk_usuario_asignaciones_asignaciones_asignacion_id",
                        column: x => x.asignacion_id,
                        principalTable: "asignaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_usuario_asignaciones_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalSchema: "seguridad",
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_usuario_asignaciones_asignacion_id",
                schema: "seguridad",
                table: "usuario_asignaciones",
                column: "asignacion_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "usuario_asignaciones",
                schema: "seguridad");
        }
    }
}
