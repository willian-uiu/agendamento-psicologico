using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PagamentosFilaPendenciasCriptografia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "NumeroContatoEmergencia",
                table: "Pacientes",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NomeContatoEmergencia",
                table: "Pacientes",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(150)",
                oldMaxLength: 150,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "EnderecoCompleto",
                table: "Pacientes",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(300)",
                oldMaxLength: 300);

            // A propriedade de concorrência "Versao" usa a coluna de sistema xmin, que já existe em toda
            // tabela do Postgres: o AddColumn gerado pelo EF foi removido (falharia ao executar).

            // "Aguardando remarcação" (5) não ocupa horário, assim como "Cancelada" (4)
            migrationBuilder.Sql("""ALTER TABLE "Consultas" DROP CONSTRAINT IF EXISTS "EX_Consultas_SemSobreposicao";""");
            migrationBuilder.Sql("""
                ALTER TABLE "Consultas"
                ADD CONSTRAINT "EX_Consultas_SemSobreposicao"
                EXCLUDE USING gist ("PsicologoId" WITH =, tstzrange("DataHora", "DataFim") WITH &&)
                WHERE ("Status" NOT IN (4, 5));
                """);

            migrationBuilder.CreateTable(
                name: "Pendencias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    ConsultaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CriadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvidaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvidaPor = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pendencias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tarefas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    ConsultaId = table.Column<Guid>(type: "uuid", nullable: false),
                    PendenciaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Tentativas = table.Column<int>(type: "integer", nullable: false),
                    ProximaTentativaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UltimoErro = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CriadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ConcluidaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tarefas", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pendencias_ConsultaId",
                table: "Pendencias",
                column: "ConsultaId");

            migrationBuilder.CreateIndex(
                name: "IX_Pendencias_ResolvidaEm",
                table: "Pendencias",
                column: "ResolvidaEm");

            migrationBuilder.CreateIndex(
                name: "IX_Tarefas_Status_ProximaTentativaEm",
                table: "Tarefas",
                columns: new[] { "Status", "ProximaTentativaEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Pendencias");

            migrationBuilder.DropTable(
                name: "Tarefas");

            migrationBuilder.Sql("""ALTER TABLE "Consultas" DROP CONSTRAINT IF EXISTS "EX_Consultas_SemSobreposicao";""");
            migrationBuilder.Sql("""
                ALTER TABLE "Consultas"
                ADD CONSTRAINT "EX_Consultas_SemSobreposicao"
                EXCLUDE USING gist ("PsicologoId" WITH =, tstzrange("DataHora", "DataFim") WITH &&)
                WHERE ("Status" <> 4);
                """);

            migrationBuilder.AlterColumn<string>(
                name: "NumeroContatoEmergencia",
                table: "Pacientes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NomeContatoEmergencia",
                table: "Pacientes",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "EnderecoCompleto",
                table: "Pacientes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");
        }
    }
}
