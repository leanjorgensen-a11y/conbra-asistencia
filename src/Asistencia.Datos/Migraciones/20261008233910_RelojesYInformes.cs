using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class RelojesYInformes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "sincroniza_cronos",
                table: "secciones",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "clave_cifrada",
                table: "relojes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "descarga_desde",
                table: "relojes",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "descarga_directa",
                table: "relojes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "descarga_hasta",
                table: "relojes",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "intervalo_minutos",
                table: "relojes",
                type: "integer",
                nullable: false,
                defaultValue: 60);

            migrationBuilder.AddColumn<bool>(
                name: "sincroniza_cronos",
                table: "relojes",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                table: "relojes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "HF19N");

            migrationBuilder.AddColumn<DateTime>(
                name: "ultima_descarga_en",
                table: "relojes",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ultima_descarga_ok",
                table: "relojes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ultima_descarga_resultado",
                table: "relojes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sincroniza_cronos",
                table: "horarios",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "informes_programados",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    informe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    frecuencia = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    hora = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    dia_semana = table.Column<int>(type: "integer", nullable: true),
                    dia_mes = table.Column<int>(type: "integer", nullable: true),
                    destinatarios = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    seccion_id = table.Column<int>(type: "integer", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    creado_por = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ultimo_envio_en = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ultimo_resultado = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ultimo_ok = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_informes_programados", x => x.id);
                    table.ForeignKey(
                        name: "fk_informes_programados_secciones_seccion_id",
                        column: x => x.seccion_id,
                        principalTable: "secciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_informes_programados_seccion_id",
                table: "informes_programados",
                column: "seccion_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "informes_programados");

            migrationBuilder.DropColumn(
                name: "sincroniza_cronos",
                table: "secciones");

            migrationBuilder.DropColumn(
                name: "clave_cifrada",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "descarga_desde",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "descarga_directa",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "descarga_hasta",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "intervalo_minutos",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "sincroniza_cronos",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "tipo",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "ultima_descarga_en",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "ultima_descarga_ok",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "ultima_descarga_resultado",
                table: "relojes");

            migrationBuilder.DropColumn(
                name: "sincroniza_cronos",
                table: "horarios");
        }
    }
}
