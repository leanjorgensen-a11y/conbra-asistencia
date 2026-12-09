using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class CorreosEnviados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correos_enviados",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    enviado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    asunto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    destinatarios = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    origen = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    informe_programado_id = table.Column<int>(type: "integer", nullable: true),
                    ok = table.Column<bool>(type: "boolean", nullable: false),
                    resultado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    usuario = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correos_enviados", x => x.id);
                    table.ForeignKey(
                        name: "fk_correos_enviados_informes_programados_informe_programado_id",
                        column: x => x.informe_programado_id,
                        principalTable: "informes_programados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_correos_enviados_enviado_en",
                table: "correos_enviados",
                column: "enviado_en");

            migrationBuilder.CreateIndex(
                name: "ix_correos_enviados_informe_programado_id",
                table: "correos_enviados",
                column: "informe_programado_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "correos_enviados");
        }
    }
}
