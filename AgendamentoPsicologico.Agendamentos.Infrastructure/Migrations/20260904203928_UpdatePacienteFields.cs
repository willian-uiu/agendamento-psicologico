using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePacienteFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContatoEmergencia",
                table: "Pacientes");

            migrationBuilder.AddColumn<string>(
                name: "CEP",
                table: "Pacientes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NomeContatoEmergencia",
                table: "Pacientes",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumeroContatoEmergencia",
                table: "Pacientes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CEP",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "NomeContatoEmergencia",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "NumeroContatoEmergencia",
                table: "Pacientes");

            migrationBuilder.AddColumn<string>(
                name: "ContatoEmergencia",
                table: "Pacientes",
                type: "character varying(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");
        }
    }
}
