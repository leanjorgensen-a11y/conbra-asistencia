using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "empleados",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    numero_reloj = table.Column<int>(type: "integer", nullable: false),
                    apellido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    cronos_id_persona = table.Column<int>(type: "integer", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    actualizado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empleados", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "relojes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                    puerto = table.Column<int>(type: "integer", nullable: true),
                    numero_equipo = table.Column<int>(type: "integer", nullable: false),
                    serie = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_relojes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "importaciones",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    archivo_nombre = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    archivo_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    reloj_id = table.Column<int>(type: "integer", nullable: true),
                    filas_leidas = table.Column<int>(type: "integer", nullable: false),
                    filas_nuevas = table.Column<int>(type: "integer", nullable: false),
                    filas_existentes = table.Column<int>(type: "integer", nullable: false),
                    filas_rechazadas = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mensaje = table.Column<string>(type: "text", nullable: true),
                    iniciada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    finalizada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_importaciones_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fichadas_originales",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    reloj_id = table.Column<int>(type: "integer", nullable: false),
                    usuario_id_raw = table.Column<int>(type: "integer", nullable: false),
                    fecha_hora = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    modo_verificacion_raw = table.Column<int>(type: "integer", nullable: false),
                    tmachine_raw = table.Column<int>(type: "integer", nullable: false),
                    emachine_raw = table.Column<int>(type: "integer", nullable: false),
                    importacion_id = table.Column<long>(type: "bigint", nullable: false),
                    registrada_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fichadas_originales", x => x.id);
                    table.ForeignKey(
                        name: "fk_fichadas_originales_importaciones_importacion_id",
                        column: x => x.importacion_id,
                        principalTable: "importaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_fichadas_originales_relojes_reloj_id",
                        column: x => x.reloj_id,
                        principalTable: "relojes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fichadas_rechazadas",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    importacion_id = table.Column<long>(type: "bigint", nullable: false),
                    numero_linea = table.Column<int>(type: "integer", nullable: false),
                    linea = table.Column<string>(type: "text", nullable: false),
                    motivo = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fichadas_rechazadas", x => x.id);
                    table.ForeignKey(
                        name: "fk_fichadas_rechazadas_importaciones_importacion_id",
                        column: x => x.importacion_id,
                        principalTable: "importaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_empleados_cronos_id_persona",
                table: "empleados",
                column: "cronos_id_persona",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_empleados_numero_reloj",
                table: "empleados",
                column: "numero_reloj",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_originales_fecha_hora",
                table: "fichadas_originales",
                column: "fecha_hora");

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_originales_importacion_id",
                table: "fichadas_originales",
                column: "importacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_originales_usuario_id_raw_fecha_hora",
                table: "fichadas_originales",
                columns: new[] { "usuario_id_raw", "fecha_hora" });

            migrationBuilder.CreateIndex(
                name: "ux_fichadas_originales_clave",
                table: "fichadas_originales",
                columns: new[] { "reloj_id", "usuario_id_raw", "fecha_hora", "modo_verificacion_raw" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fichadas_rechazadas_importacion_id_numero_linea",
                table: "fichadas_rechazadas",
                columns: new[] { "importacion_id", "numero_linea" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_importaciones_archivo_sha256",
                table: "importaciones",
                column: "archivo_sha256");

            migrationBuilder.CreateIndex(
                name: "ix_importaciones_reloj_id",
                table: "importaciones",
                column: "reloj_id");

            migrationBuilder.CreateIndex(
                name: "ix_relojes_ip_numero_equipo",
                table: "relojes",
                columns: new[] { "ip", "numero_equipo" },
                unique: true);

            // Las fichadas originales son evidencia: no se modifican ni se borran.
            migrationBuilder.Sql("""
                CREATE FUNCTION fichadas_originales_inmutables() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'fichadas_originales es de solo insercion (% no permitido)', TG_OP;
                END $$;

                CREATE TRIGGER tr_fichadas_originales_inmutables
                    BEFORE UPDATE OR DELETE ON fichadas_originales
                    FOR EACH ROW EXECUTE FUNCTION fichadas_originales_inmutables();

                CREATE TRIGGER tr_fichadas_originales_sin_truncate
                    BEFORE TRUNCATE ON fichadas_originales
                    FOR EACH STATEMENT EXECUTE FUNCTION fichadas_originales_inmutables();
                """);

            // Relacion fichada -> empleado: usuario_id_raw del reloj = numero_reloj del empleado.
            // LEFT JOIN para que las fichadas sin empleado sigan visibles.
            migrationBuilder.Sql("""
                CREATE VIEW v_fichadas AS
                SELECT f.id AS fichada_id, f.reloj_id, f.usuario_id_raw, f.fecha_hora,
                       f.fecha_hora::date AS fecha, f.modo_verificacion_raw,
                       e.id AS empleado_id, e.apellido, e.nombre
                FROM fichadas_originales f
                LEFT JOIN empleados e ON e.numero_reloj = f.usuario_id_raw;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_fichadas;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tr_fichadas_originales_inmutables ON fichadas_originales;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tr_fichadas_originales_sin_truncate ON fichadas_originales;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS fichadas_originales_inmutables();");
            migrationBuilder.DropTable(
                name: "empleados");

            migrationBuilder.DropTable(
                name: "fichadas_originales");

            migrationBuilder.DropTable(
                name: "fichadas_rechazadas");

            migrationBuilder.DropTable(
                name: "importaciones");

            migrationBuilder.DropTable(
                name: "relojes");
        }
    }
}
