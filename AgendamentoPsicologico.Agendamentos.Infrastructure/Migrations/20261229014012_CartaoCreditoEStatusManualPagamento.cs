using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CartaoCreditoEStatusManualPagamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FormaPagamento",
                table: "Consultas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ObservacaoPagamento",
                table: "Consultas",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PagamentoAlteradoManualmenteEm",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PagamentoAlteradoManualmentePor",
                table: "Consultas",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Parcelas",
                table: "Consultas",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FormaPagamento",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "ObservacaoPagamento",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "PagamentoAlteradoManualmenteEm",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "PagamentoAlteradoManualmentePor",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "Parcelas",
                table: "Consultas");
        }
    }
}
