using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PacotesDesconto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DescontoPacotePercentual",
                table: "Psicologos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "QuantidadeMinimaPacote",
                table: "Psicologos",
                type: "integer",
                nullable: false,
                defaultValue: 4);

            migrationBuilder.AddColumn<decimal>(
                name: "DescontoPercentual",
                table: "Consultas",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "PacoteId",
                table: "Consultas",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Consultas_PacoteId",
                table: "Consultas",
                column: "PacoteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Consultas_PacoteId",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "DescontoPacotePercentual",
                table: "Psicologos");

            migrationBuilder.DropColumn(
                name: "QuantidadeMinimaPacote",
                table: "Psicologos");

            migrationBuilder.DropColumn(
                name: "DescontoPercentual",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "PacoteId",
                table: "Consultas");
        }
    }
}
