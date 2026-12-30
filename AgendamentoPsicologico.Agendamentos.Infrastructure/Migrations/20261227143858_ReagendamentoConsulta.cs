using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReagendamentoConsulta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CancelamentoOnlineBloqueado",
                table: "Consultas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DataHoraAnterior",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantidadeReagendamentos",
                table: "Consultas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReagendadaEm",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReagendadaPor",
                table: "Consultas",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelamentoOnlineBloqueado",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "DataHoraAnterior",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "QuantidadeReagendamentos",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "ReagendadaEm",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "ReagendadaPor",
                table: "Consultas");
        }
    }
}
