using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class UsuarioAutogestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "clave_cambiada_en",
                schema: "seguridad",
                table: "usuarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "foto_actualizada",
                schema: "seguridad",
                table: "usuarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "usuario_fotos",
                schema: "seguridad",
                columns: table => new
                {
                    usuario_id = table.Column<string>(type: "text", nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario_fotos", x => x.usuario_id);
                    table.ForeignKey(
                        name: "fk_usuario_fotos_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalSchema: "seguridad",
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "usuario_fotos",
                schema: "seguridad");

            migrationBuilder.DropColumn(
                name: "clave_cambiada_en",
                schema: "seguridad",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "foto_actualizada",
                schema: "seguridad",
                table: "usuarios");
        }
    }
}
