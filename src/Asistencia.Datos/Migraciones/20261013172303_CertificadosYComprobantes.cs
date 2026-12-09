using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class CertificadosYComprobantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dias_que_cubre",
                table: "justificaciones",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "pide_comprobante",
                table: "justificaciones",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "novedad_adjuntos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    novedad_id = table.Column<int>(type: "integer", nullable: false),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tipo_contenido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    subido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    subido_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_novedad_adjuntos", x => x.id);
                    table.ForeignKey(
                        name: "fk_novedad_adjuntos_novedades_novedad_id",
                        column: x => x.novedad_id,
                        principalTable: "novedades",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_novedad_adjuntos_novedad_id",
                table: "novedad_adjuntos",
                column: "novedad_id");

            // Valores iniciales: "CM X 48 HS" cubre 2 dias; los certificados y la ART piden el comprobante.
            migrationBuilder.Sql("""
                UPDATE justificaciones SET dias_que_cubre = (substring(descripcion from '(\d+)\s*HS')::int / 24)
                WHERE descripcion ~* '\d+\s*HS' AND (substring(descripcion from '(\d+)\s*HS')::int % 24) = 0
                  AND substring(descripcion from '(\d+)\s*HS')::int > 0;
                UPDATE justificaciones SET pide_comprobante = true
                WHERE descripcion ~* '^(CM|CERT)' OR descripcion ~* 'CERTIFICADO' OR descripcion ~* '^A\.?R\.?T';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "novedad_adjuntos");

            migrationBuilder.DropColumn(
                name: "dias_que_cubre",
                table: "justificaciones");

            migrationBuilder.DropColumn(
                name: "pide_comprobante",
                table: "justificaciones");
        }
    }
}
