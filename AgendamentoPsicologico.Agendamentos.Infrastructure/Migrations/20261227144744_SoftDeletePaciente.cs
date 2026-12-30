using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SoftDeletePaciente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ExcluidoEm",
                table: "Pacientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExcluidoPor",
                table: "Pacientes",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_ExcluidoEm",
                table: "Pacientes",
                column: "ExcluidoEm");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pacientes_ExcluidoEm",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "ExcluidoEm",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "ExcluidoPor",
                table: "Pacientes");
        }
    }
}
