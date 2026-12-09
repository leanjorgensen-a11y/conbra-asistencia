using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EstadoSistema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cortes_servidor",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    desde = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    hasta = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    origen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cortes_servidor", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "latidos",
                columns: table => new
                {
                    servicio = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ultimo_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    iniciado_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    equipo_iniciado_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_latidos", x => x.servicio);
                });

            migrationBuilder.CreateTable(
                name: "respaldos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    fecha = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    archivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    bytes = table.Column<long>(type: "bigint", nullable: false),
                    segundos = table.Column<int>(type: "integer", nullable: false),
                    en_servidor = table.Column<int>(type: "integer", nullable: false),
                    nas_ok = table.Column<bool>(type: "boolean", nullable: true),
                    en_nas = table.Column<int>(type: "integer", nullable: true),
                    mensaje = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_respaldos", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cortes_servidor_desde",
                table: "cortes_servidor",
                column: "desde");

            migrationBuilder.CreateIndex(
                name: "ix_respaldos_fecha",
                table: "respaldos",
                column: "fecha");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cortes_servidor");

            migrationBuilder.DropTable(
                name: "latidos");

            migrationBuilder.DropTable(
                name: "respaldos");
        }
    }
}
