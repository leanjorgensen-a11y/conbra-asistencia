using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class HorariosCronos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "calcula_extras",
                table: "empleados",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "cuil",
                table: "empleados",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_alta",
                table: "empleados",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_baja",
                table: "empleados",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legajo",
                table: "empleados",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sabado_ingles",
                table: "empleados",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "conceptos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    etiqueta = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tipo = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    unidad_minutos = table.Column<int>(type: "integer", nullable: false),
                    tolerancia_minutos = table.Column<int>(type: "integer", nullable: false),
                    cronos_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conceptos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "feriados",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    descripcion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    paga_normales = table.Column<bool>(type: "boolean", nullable: false),
                    paga_feriado = table.Column<bool>(type: "boolean", nullable: false),
                    cruce_dia = table.Column<bool>(type: "boolean", nullable: false),
                    cronos_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feriados", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "horarios",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    calculo_cronos = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                    horas_fijas_minutos = table.Column<int>(type: "integer", nullable: true),
                    tolerancia_entrada1 = table.Column<int>(type: "integer", nullable: false),
                    tolerancia_entrada2 = table.Column<int>(type: "integer", nullable: false),
                    tolerancia_salida1 = table.Column<int>(type: "integer", nullable: false),
                    tolerancia_salida2 = table.Column<int>(type: "integer", nullable: false),
                    pausa_descontar = table.Column<bool>(type: "boolean", nullable: false),
                    pausa_paga_extra = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    cronos_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_horarios", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "justificaciones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    paga_horas = table.Column<bool>(type: "boolean", nullable: false),
                    exportacion_horas = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    exportacion_veces = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    cronos_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_justificaciones", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "empleado_horarios",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    empleado_id = table.Column<int>(type: "integer", nullable: false),
                    horario_id = table.Column<int>(type: "integer", nullable: false),
                    vigente_desde = table.Column<DateOnly>(type: "date", nullable: false),
                    vigente_hasta = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empleado_horarios", x => x.id);
                    table.ForeignKey(
                        name: "fk_empleado_horarios_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_empleado_horarios_horarios_horario_id",
                        column: x => x.horario_id,
                        principalTable: "horarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "jornadas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    horario_id = table.Column<int>(type: "integer", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    dias_semana = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: false),
                    dias_ciclo = table.Column<int>(type: "integer", nullable: true),
                    entrada1 = table.Column<int>(type: "integer", nullable: true),
                    salida1 = table.Column<int>(type: "integer", nullable: true),
                    entrada2 = table.Column<int>(type: "integer", nullable: true),
                    salida2 = table.Column<int>(type: "integer", nullable: true),
                    ventana_desde = table.Column<int>(type: "integer", nullable: true),
                    ventana_hasta = table.Column<int>(type: "integer", nullable: true),
                    pausa_desde = table.Column<int>(type: "integer", nullable: true),
                    pausa_hasta = table.Column<int>(type: "integer", nullable: true),
                    pausa_minutos = table.Column<int>(type: "integer", nullable: true),
                    concepto_antes_id = table.Column<int>(type: "integer", nullable: true),
                    concepto_dentro_id = table.Column<int>(type: "integer", nullable: true),
                    concepto_despues_id = table.Column<int>(type: "integer", nullable: true),
                    concepto1_id = table.Column<int>(type: "integer", nullable: true),
                    cantidad1 = table.Column<int>(type: "integer", nullable: true),
                    concepto2_id = table.Column<int>(type: "integer", nullable: true),
                    cantidad2 = table.Column<int>(type: "integer", nullable: true),
                    concepto3_id = table.Column<int>(type: "integer", nullable: true),
                    cantidad3 = table.Column<int>(type: "integer", nullable: true),
                    entrada_tope = table.Column<int>(type: "integer", nullable: true),
                    entrada_minima = table.Column<int>(type: "integer", nullable: true),
                    cambio_dia = table.Column<int>(type: "integer", nullable: true),
                    cronos_id = table.Column<int>(type: "integer", nullable: true),
                    cronos_tabla = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jornadas", x => x.id);
                    table.ForeignKey(
                        name: "fk_jornadas_conceptos_concepto1_id",
                        column: x => x.concepto1_id,
                        principalTable: "conceptos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jornadas_conceptos_concepto2_id",
                        column: x => x.concepto2_id,
                        principalTable: "conceptos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jornadas_conceptos_concepto3_id",
                        column: x => x.concepto3_id,
                        principalTable: "conceptos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jornadas_conceptos_concepto_antes_id",
                        column: x => x.concepto_antes_id,
                        principalTable: "conceptos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jornadas_conceptos_concepto_dentro_id",
                        column: x => x.concepto_dentro_id,
                        principalTable: "conceptos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jornadas_conceptos_concepto_despues_id",
                        column: x => x.concepto_despues_id,
                        principalTable: "conceptos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jornadas_horarios_horario_id",
                        column: x => x.horario_id,
                        principalTable: "horarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "novedades",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tipo = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: false),
                    dias_semana = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: false),
                    horario_id = table.Column<int>(type: "integer", nullable: true),
                    justificacion_id = table.Column<int>(type: "integer", nullable: true),
                    anormalidad = table.Column<int>(type: "integer", nullable: true),
                    feriado_paga_normales = table.Column<bool>(type: "boolean", nullable: false),
                    feriado_paga_extras = table.Column<bool>(type: "boolean", nullable: false),
                    feriado_cruce_dia = table.Column<bool>(type: "boolean", nullable: false),
                    cronos_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_novedades", x => x.id);
                    table.ForeignKey(
                        name: "fk_novedades_horarios_horario_id",
                        column: x => x.horario_id,
                        principalTable: "horarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_novedades_justificaciones_justificacion_id",
                        column: x => x.justificacion_id,
                        principalTable: "justificaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "novedad_empleados",
                columns: table => new
                {
                    novedad_id = table.Column<int>(type: "integer", nullable: false),
                    empleado_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_novedad_empleados", x => new { x.novedad_id, x.empleado_id });
                    table.ForeignKey(
                        name: "fk_novedad_empleados_empleados_empleado_id",
                        column: x => x.empleado_id,
                        principalTable: "empleados",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_novedad_empleados_novedades_novedad_id",
                        column: x => x.novedad_id,
                        principalTable: "novedades",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_conceptos_codigo",
                table: "conceptos",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_conceptos_cronos_id",
                table: "conceptos",
                column: "cronos_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_empleado_horarios_empleado_id_vigente_desde",
                table: "empleado_horarios",
                columns: new[] { "empleado_id", "vigente_desde" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_empleado_horarios_horario_id",
                table: "empleado_horarios",
                column: "horario_id");

            migrationBuilder.CreateIndex(
                name: "ix_feriados_cronos_id",
                table: "feriados",
                column: "cronos_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_feriados_fecha",
                table: "feriados",
                column: "fecha",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_horarios_cronos_id",
                table: "horarios",
                column: "cronos_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_concepto_antes_id",
                table: "jornadas",
                column: "concepto_antes_id");

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_concepto_dentro_id",
                table: "jornadas",
                column: "concepto_dentro_id");

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_concepto_despues_id",
                table: "jornadas",
                column: "concepto_despues_id");

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_concepto1_id",
                table: "jornadas",
                column: "concepto1_id");

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_concepto2_id",
                table: "jornadas",
                column: "concepto2_id");

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_concepto3_id",
                table: "jornadas",
                column: "concepto3_id");

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_cronos_tabla_cronos_id",
                table: "jornadas",
                columns: new[] { "cronos_tabla", "cronos_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_jornadas_horario_id_orden",
                table: "jornadas",
                columns: new[] { "horario_id", "orden" });

            migrationBuilder.CreateIndex(
                name: "ix_justificaciones_codigo",
                table: "justificaciones",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_justificaciones_cronos_id",
                table: "justificaciones",
                column: "cronos_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_novedad_empleados_empleado_id",
                table: "novedad_empleados",
                column: "empleado_id");

            migrationBuilder.CreateIndex(
                name: "ix_novedades_cronos_id",
                table: "novedades",
                column: "cronos_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_novedades_desde_hasta",
                table: "novedades",
                columns: new[] { "desde", "hasta" });

            migrationBuilder.CreateIndex(
                name: "ix_novedades_horario_id",
                table: "novedades",
                column: "horario_id");

            migrationBuilder.CreateIndex(
                name: "ix_novedades_justificacion_id",
                table: "novedades",
                column: "justificacion_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "empleado_horarios");

            migrationBuilder.DropTable(
                name: "feriados");

            migrationBuilder.DropTable(
                name: "jornadas");

            migrationBuilder.DropTable(
                name: "novedad_empleados");

            migrationBuilder.DropTable(
                name: "conceptos");

            migrationBuilder.DropTable(
                name: "novedades");

            migrationBuilder.DropTable(
                name: "horarios");

            migrationBuilder.DropTable(
                name: "justificaciones");

            migrationBuilder.DropColumn(
                name: "calcula_extras",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "cuil",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "fecha_alta",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "fecha_baja",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "legajo",
                table: "empleados");

            migrationBuilder.DropColumn(
                name: "sabado_ingles",
                table: "empleados");
        }
    }
}
