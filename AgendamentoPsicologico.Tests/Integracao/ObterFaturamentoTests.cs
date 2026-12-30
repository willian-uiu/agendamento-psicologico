using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Exportacao;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class ObterFaturamentoTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();
        private static readonly AgendaOptions AgendaPadrao = new() { TimeZone = "America/Sao_Paulo" };

        public ObterFaturamentoTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        private static ObterFaturamentoUseCase CriarFaturamentoUseCase(ApplicationDbContext context) =>
            new(new ConsultaRepository(context), new PacienteRepository(context), AgendaPadrao);

        private static Consulta NovaConsultaComValor(Guid psicologoId, DateTime dataHoraUtc, decimal valor, Guid? pacienteId = null, string nome = "Paciente Faturamento") =>
            new(pacienteId ?? Guid.NewGuid(), nome, "faturamento@teste.local", psicologoId, dataHoraUtc, valor, 50);

        private static DateTime LocalParaUtc(int ano, int mes, int dia, int hora, int minuto = 0)
        {
            var fuso = AgendaPadrao.ObterFusoHorario();
            var local = new DateTime(ano, mes, dia, hora, minuto, 0, DateTimeKind.Unspecified);
            return TimeZoneInfo.ConvertTimeToUtc(local, fuso);
        }

        [Fact]
        public async Task Faturamento_soma_apenas_consultas_pagas_confirmadas_e_aguardando_remarcacao()
        {
            // Usa uma data futura estável para garantir validade no construtor de Consulta
            var ano = DateTime.UtcNow.Year + 1;
            var referenciaUtc = LocalParaUtc(ano, 3, 15, 12);

            // Confirmada (200)
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 3, 10, 10), 200m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            // Paga (150)
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 3, 15, 14), 150m), c =>
            {
                c.RegistrarPagamento();
            });

            // AguardandoRemarcacao (100 - paga tardiamente)
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 3, 20, 16), 100m), c =>
            {
                c.Expirar();
                c.MarcarAguardandoRemarcacao();
            });

            // Pendente (não entra)
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 3, 18, 9), 300m));

            // Cancelada explicitamente (não entra)
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 3, 19, 9), 250m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
                c.Cancelar("admin@teste.local", "Teste", porAdmin: true, DateTime.UtcNow);
            });

            // Outro psicólogo no mesmo mês (não entra)
            await InserirAsync(_banco, NovaConsultaComValor(Guid.NewGuid(), LocalParaUtc(ano, 3, 15, 11), 500m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using var context = _banco.CriarContexto();
            var useCase = CriarFaturamentoUseCase(context);

            var res = await useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Mes, agoraUtc: referenciaUtc);

            Assert.Equal("mes", res.Periodo);
            Assert.Equal("dia", res.Granularidade);
            Assert.Equal($"{ano}-03-01", res.DataInicio);
            Assert.Equal($"{ano}-03-31", res.DataFim);
            Assert.Equal(450m, res.Total);
            Assert.Equal(3, res.QuantidadeSessoesPagas);
            Assert.Equal(150m, res.TicketMedio);
            Assert.Equal(31, res.Serie.Count);
            Assert.Equal(3, res.Detalhes.Count);
            Assert.Equal(200m, res.Serie.Single(p => p.Chave == $"{ano}-03-10").Valor);
            Assert.Equal(150m, res.Serie.Single(p => p.Chave == $"{ano}-03-15").Valor);
            Assert.Equal(100m, res.Serie.Single(p => p.Chave == $"{ano}-03-20").Valor);
        }

        [Fact]
        public async Task Faturamento_hoje_respeita_fuso_sao_paulo_e_agrupa_por_hora()
        {
            var ano = DateTime.UtcNow.Year + 1;
            var referenciaUtc = LocalParaUtc(ano, 6, 10, 15);

            // 23:00 em São Paulo = 02:00 UTC do dia seguinte, mas ainda pertence ao dia 10 local
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 6, 10, 23), 180m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 6, 10, 9), 120m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using var context = _banco.CriarContexto();
            var useCase = CriarFaturamentoUseCase(context);

            var res = await useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Hoje, agoraUtc: referenciaUtc);

            Assert.Equal("hoje", res.Periodo);
            Assert.Equal("hora", res.Granularidade);
            Assert.Equal($"{ano}-06-10", res.DataInicio);
            Assert.Equal($"{ano}-06-10", res.DataFim);
            Assert.Equal(300m, res.Total);
            Assert.Equal(2, res.QuantidadeSessoesPagas);
            Assert.Equal(150m, res.TicketMedio);
            Assert.Equal(120m, res.Serie.Single(p => p.Chave == "09").Valor);
            Assert.Equal(180m, res.Serie.Single(p => p.Chave == "23").Valor);
        }

        [Fact]
        public async Task Faturamento_semana_e_ano_retornam_granularidades_esperadas()
        {
            var ano = DateTime.UtcNow.Year + 1;
            var referenciaUtc = LocalParaUtc(ano, 4, 15, 10);

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 4, 15, 11), 220m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 8, 5, 14), 180m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using var context = _banco.CriarContexto();
            var useCase = CriarFaturamentoUseCase(context);

            var semana = await useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Semana, agoraUtc: referenciaUtc);
            Assert.Equal("dia", semana.Granularidade);
            Assert.Equal(7, semana.Serie.Count);
            Assert.Equal(220m, semana.Total);

            var anual = await useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Ano, agoraUtc: referenciaUtc);
            Assert.Equal("mes", anual.Granularidade);
            Assert.Equal(12, anual.Serie.Count);
            Assert.Equal(400m, anual.Total);
            Assert.Equal(2, anual.QuantidadeSessoesPagas);
            Assert.Equal(220m, anual.Serie.Single(p => p.Chave == $"{ano}-04").Valor);
            Assert.Equal(180m, anual.Serie.Single(p => p.Chave == $"{ano}-08").Valor);
        }

        [Fact]
        public async Task Faturamento_personalizado_valida_intervalo_e_ajusta_granularidade()
        {
            var ano = DateTime.UtcNow.Year + 1;

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 1, 10, 10), 160m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 3, 20, 10), 140m), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using var context = _banco.CriarContexto();
            var useCase = CriarFaturamentoUseCase(context);

            // Intervalo longo (> 45 dias) agrupa por mês
            var longo = await useCase.ExecutarAsync(
                _psicologoId,
                PeriodoFaturamento.Personalizado,
                new DateOnly(ano, 1, 1),
                new DateOnly(ano, 3, 31));

            Assert.Equal("mes", longo.Granularidade);
            Assert.Equal(3, longo.Serie.Count);
            Assert.Equal(300m, longo.Total);
            Assert.Equal(2, longo.QuantidadeSessoesPagas);

            // Intervalo curto (<= 45 dias) agrupa por dia
            var curto = await useCase.ExecutarAsync(
                _psicologoId,
                PeriodoFaturamento.Personalizado,
                new DateOnly(ano, 1, 1),
                new DateOnly(ano, 1, 15));

            Assert.Equal("dia", curto.Granularidade);
            Assert.Equal(15, curto.Serie.Count);
            Assert.Equal(160m, curto.Total);

            // Validações de erro
            await Assert.ThrowsAsync<DomainValidationException>(() =>
                useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Personalizado, null, new DateOnly(ano, 1, 15)));

            await Assert.ThrowsAsync<DomainValidationException>(() =>
                useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Personalizado, new DateOnly(ano, 2, 10), new DateOnly(ano, 2, 1)));

            await Assert.ThrowsAsync<DomainValidationException>(() =>
                useCase.ExecutarAsync(_psicologoId, PeriodoFaturamento.Personalizado, new DateOnly(ano, 1, 1), new DateOnly(ano + 3, 1, 1)));
        }

        [Fact]
        public async Task Detalhes_e_exportacao_xlsx_receita_saude_trazem_nome_cpf_formatado_data_e_valor()
        {
            var ano = DateTime.UtcNow.Year + 1;
            var referenciaUtc = LocalParaUtc(ano, 9, 15, 12);

            var paciente = new Paciente(
                Guid.NewGuid(),
                "Maria Oliveira da Silva",
                $"maria-{Guid.NewGuid():N}@teste.local",
                "52998224725",
                "11999999999",
                new DateTime(1990, 4, 20, 0, 0, 0, DateTimeKind.Utc),
                "01001000",
                "Rua das Flores, 123",
                "João",
                "11988888888",
                aceiteTermos: true,
                valorSessao: 180m,
                duracaoMinutos: 50);

            await using (var context = _banco.CriarContexto())
            {
                context.Pacientes.Add(paciente);
                await context.SaveChangesAsync();
            }

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 9, 5, 10), 180m, paciente.Id, paciente.Nome), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 9, 12, 23), 162m, paciente.Id, paciente.Nome), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            // Consulta pendente não entra na exportação
            await InserirAsync(_banco, NovaConsultaComValor(_psicologoId, LocalParaUtc(ano, 9, 18, 10), 180m, paciente.Id, paciente.Nome));

            FaturamentoResult res;
            await using (var context = _banco.CriarContexto())
            {
                res = await CriarFaturamentoUseCase(context).ExecutarAsync(_psicologoId, PeriodoFaturamento.Mes, agoraUtc: referenciaUtc);
            }

            Assert.Equal(2, res.Detalhes.Count);
            Assert.Equal("Maria Oliveira da Silva", res.Detalhes[0].NomeCompleto);
            Assert.Equal("529.982.247-25", res.Detalhes[0].Cpf);
            Assert.Equal($"05/09/{ano}", res.Detalhes[0].Data);
            Assert.Equal(180m, res.Detalhes[0].Valor);

            // 23:00 local continua no dia 12/09 no fuso de São Paulo
            Assert.Equal($"12/09/{ano}", res.Detalhes[1].Data);
            Assert.Equal(162m, res.Detalhes[1].Valor);

            // Valida a estrutura real do arquivo .xlsx (ZIP + XML OpenXML)
            var xlsxBytes = GeradorPlanilhaReceitaSaude.Gerar(res);
            Assert.True(xlsxBytes.Length > 0);
            Assert.Equal($"receita-saude-{ano}-09-01-a-{ano}-09-30.xlsx", GeradorPlanilhaReceitaSaude.NomeArquivo(res));

            using var ms = new MemoryStream(xlsxBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
            Assert.NotNull(zip.GetEntry("_rels/.rels"));
            Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
            Assert.NotNull(zip.GetEntry("xl/_rels/workbook.xml.rels"));
            Assert.NotNull(zip.GetEntry("xl/styles.xml"));

            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml");
            Assert.NotNull(sheetEntry);

            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            using var sheetStream = sheetEntry!.Open();
            var doc = XDocument.Load(sheetStream);

            var rows = doc.Descendants(ns + "row").ToList();
            Assert.Equal(4, rows.Count); // Cabeçalho + 2 lançamentos + Total

            string ValorCelula(XElement row, string colRef)
            {
                var cell = row.Elements(ns + "c").Single(c => c.Attribute("r")?.Value == colRef);
                return cell.Element(ns + "is")?.Element(ns + "t")?.Value
                    ?? cell.Element(ns + "v")?.Value
                    ?? string.Empty;
            }

            Assert.Equal("Nome Completo", ValorCelula(rows[0], "A1"));
            Assert.Equal("CPF", ValorCelula(rows[0], "B1"));
            Assert.Equal("Data", ValorCelula(rows[0], "C1"));
            Assert.Equal("Valor (R$)", ValorCelula(rows[0], "D1"));

            Assert.Equal("Maria Oliveira da Silva", ValorCelula(rows[1], "A2"));
            Assert.Equal("529.982.247-25", ValorCelula(rows[1], "B2"));
            Assert.Equal($"05/09/{ano}", ValorCelula(rows[1], "C2"));
            Assert.Equal("180.00", ValorCelula(rows[1], "D2"));

            Assert.Equal("Total", ValorCelula(rows[3], "A4"));
            Assert.Equal("2 sessões", ValorCelula(rows[3], "C4"));
            var totalCell = rows[3].Elements(ns + "c").Single(c => c.Attribute("r")?.Value == "D4");
            Assert.Equal("SUM(D2:D3)", totalCell.Element(ns + "f")?.Value);
            Assert.Equal("342.00", totalCell.Element(ns + "v")?.Value);
        }

        [Fact]
        public void Lote_csv_receita_saude_segue_layout_oficial_12_colunas_e_valida_regras()
        {
            var resultado = new FaturamentoResult(
                Periodo: "mes",
                DataInicio: "2026-12-01",
                DataFim: "2026-12-31",
                Granularidade: "dia",
                Total: 1650.50m,
                QuantidadeSessoesPagas: 2,
                TicketMedio: 825.25m,
                Serie: Array.Empty<PontoFaturamento>(),
                Detalhes: new[]
                {
                    new DetalheFaturamento(Guid.NewGuid(), "Maria Silva", "529.982.247-25", "15/12/2026", "13/12/2026", 1500.50m),
                    new DetalheFaturamento(Guid.NewGuid(), "João Souza", "52998224725", "20/12/2026", "14/12/2026", 150m),
                });

            var bytes = GeradorLoteReceitaSaudeCsv.Gerar(resultado);
            Assert.Equal("lote-receita-saude-2026-12-01-a-2026-12-31.csv", GeradorLoteReceitaSaudeCsv.NomeArquivo(resultado));

            var texto = Encoding.Latin1.GetString(bytes);
            var linhas = texto.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, linhas.Length); // Sem cabeçalho

            var c1 = linhas[0].Split(';');
            Assert.Equal(12, c1.Length);
            Assert.Equal("13/12/2026", c1[0]);
            Assert.Equal("R01.001.001", c1[1]);
            Assert.Equal("255", c1[2]);
            Assert.Equal("1500,50", c1[3]); // Vírgula decimal, sem ponto de milhar
            Assert.Equal("", c1[4]);
            Assert.Contains("15/12/2026", c1[5]);
            Assert.Equal("PF", c1[6]);
            Assert.Equal("52998224725", c1[7]);
            Assert.Equal("52998224725", c1[8]);
            Assert.Equal("", c1[9]);
            Assert.Equal("", c1[10]);
            Assert.Equal("", c1[11]);

            // Rejeita anos-calendário misturados no mesmo arquivo
            var anosDiferentes = resultado with
            {
                Detalhes = new[]
                {
                    new DetalheFaturamento(Guid.NewGuid(), "Maria", "52998224725", "30/12/2026", "30/12/2026", 150m),
                    new DetalheFaturamento(Guid.NewGuid(), "Maria", "52998224725", "05/01/2027", "05/01/2027", 150m),
                }
            };
            Assert.Throws<DomainValidationException>(() => GeradorLoteReceitaSaudeCsv.Gerar(anosDiferentes));

            // Rejeita paciente sem CPF válido
            var semCpf = resultado with
            {
                Detalhes = new[]
                {
                    new DetalheFaturamento(Guid.NewGuid(), "Sem CPF", "", "15/12/2026", "13/12/2026", 150m),
                }
            };
            Assert.Throws<DomainValidationException>(() => GeradorLoteReceitaSaudeCsv.Gerar(semCpf));

            // Rejeita período vazio
            var vazio = resultado with { Detalhes = Array.Empty<DetalheFaturamento>() };
            Assert.Throws<DomainValidationException>(() => GeradorLoteReceitaSaudeCsv.Gerar(vazio));
        }
    }
}
