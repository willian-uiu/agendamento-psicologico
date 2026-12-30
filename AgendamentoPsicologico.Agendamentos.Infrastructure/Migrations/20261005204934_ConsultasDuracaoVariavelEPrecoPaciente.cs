using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConsultasDuracaoVariavelEPrecoPaciente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Consultas_PsicologoId_DataHora",
                table: "Consultas");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.AddColumn<bool>(
                name: "Ativo",
                table: "Pacientes",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CondicoesAtualizadasEm",
                table: "Pacientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CondicoesAtualizadasPor",
                table: "Pacientes",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DuracaoMinutos",
                table: "Pacientes",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "TipoAtendimento",
                table: "Pacientes",
                type: "integer",
                nullable: false,
                defaultValue: 1); // Padrao

            migrationBuilder.AddColumn<decimal>(
                name: "ValorSessao",
                table: "Pacientes",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 150m);

            migrationBuilder.AddColumn<DateTime>(
                name: "DataFim",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "DuracaoMinutos",
                table: "Consultas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Valor",
                table: "Consultas",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateIndex(
                name: "IX_Consultas_PsicologoId_DataHora",
                table: "Consultas",
                columns: new[] { "PsicologoId", "DataHora" });

            // Consultas anteriores tinham 1h fixa e preço de teste de R$ 1,00
            migrationBuilder.Sql("""
                UPDATE "Consultas"
                SET "DuracaoMinutos" = 60,
                    "DataFim" = "DataHora" + interval '60 minutes',
                    "Valor" = 1.00;
                """);

            // Impede consultas sobrepostas do mesmo psicólogo (inclusive em pedidos simultâneos);
            // canceladas (Status 4) liberam o intervalo. O EF não modela EXCLUDE, por isso SQL direto.
            migrationBuilder.Sql("""
                ALTER TABLE "Consultas"
                ADD CONSTRAINT "EX_Consultas_SemSobreposicao"
                EXCLUDE USING gist ("PsicologoId" WITH =, tstzrange("DataHora", "DataFim") WITH &&)
                WHERE ("Status" <> 4);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""ALTER TABLE "Consultas" DROP CONSTRAINT IF EXISTS "EX_Consultas_SemSobreposicao";""");

            migrationBuilder.DropIndex(
                name: "IX_Consultas_PsicologoId_DataHora",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "Ativo",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "CondicoesAtualizadasEm",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "CondicoesAtualizadasPor",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "DuracaoMinutos",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "TipoAtendimento",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "ValorSessao",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "DataFim",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "DuracaoMinutos",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "Valor",
                table: "Consultas");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateIndex(
                name: "IX_Consultas_PsicologoId_DataHora",
                table: "Consultas",
                columns: new[] { "PsicologoId", "DataHora" },
                unique: true,
                filter: "\"Status\" <> 4");
        }
    }
}
