using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asistencia.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class EditorHorarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(name: "calculo_cronos", table: "horarios", newName: "calculo");

            migrationBuilder.AddColumn<string>(
                name: "pausa_descuento", table: "horarios", type: "character varying(1)", maxLength: 1,
                nullable: false, defaultValue: "N");
            migrationBuilder.AddColumn<bool>(
                name: "rotativo", table: "horarios", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<DateOnly>(
                name: "inicio_rotacion", table: "empleado_horarios", type: "date", nullable: true);

            // Antes "rotativo" era un tipo mas; ahora es aparte del tipo de jornada (un flexible tambien rota).
            // pausa_descontar (si/no) pasa a las tres opciones de Cronos: N no, T teorica, R real.
            migrationBuilder.Sql("""
                UPDATE horarios SET pausa_descuento = 'T' WHERE pausa_descontar;
                UPDATE horarios h SET rotativo = true
                WHERE h.tipo = 'ROTATIVO' OR EXISTS (SELECT 1 FROM jornadas j WHERE j.horario_id = h.id AND j.dias_ciclo IS NOT NULL);
                UPDATE horarios SET tipo = 'CORRIDO' WHERE tipo = 'ROTATIVO';
                """);

            migrationBuilder.DropColumn(name: "pausa_descontar", table: "horarios");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "pausa_descontar", table: "horarios", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.Sql("""
                UPDATE horarios SET pausa_descontar = pausa_descuento <> 'N';
                UPDATE horarios SET tipo = 'ROTATIVO' WHERE rotativo AND tipo = 'CORRIDO';
                """);
            migrationBuilder.DropColumn(name: "pausa_descuento", table: "horarios");
            migrationBuilder.DropColumn(name: "rotativo", table: "horarios");
            migrationBuilder.DropColumn(name: "inicio_rotacion", table: "empleado_horarios");
            migrationBuilder.RenameColumn(name: "calculo", table: "horarios", newName: "calculo_cronos");
        }
    }
}
