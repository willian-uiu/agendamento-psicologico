using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class PacotesTests
    {
        private readonly PostgresFixture _banco;

        public PacotesTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        private sealed class FakeAgendaService : IAgendaPsicologoService
        {
            private readonly IReadOnlyList<DateTime> _horarios;

            public FakeAgendaService(IEnumerable<DateTime> horarios) => _horarios = horarios.ToList();

            public Task<IEnumerable<DateTime>> ObterHorariosDisponiveisAsync(
                Guid psicologoId,
                DateTime inicio,
                DateTime fim,
                int duracaoMinutos,
                (DateTime Inicio, DateTime Fim)? intervaloIgnorar = null) =>
                Task.FromResult<IEnumerable<DateTime>>(_horarios);

            public Task<IReadOnlyList<EventoAgenda>> ObterEventosAsync(DateTime inicioUtc, DateTime fimUtc) =>
                Task.FromResult<IReadOnlyList<EventoAgenda>>(Array.Empty<EventoAgenda>());
        }

        private async Task<(Psicologo Psicologo, Paciente Paciente, AgendaOptions Opcoes)> PrepararCenarioAsync(
            decimal valorPaciente = 150m,
            TipoAtendimento tipoPaciente = TipoAtendimento.Padrao,
            int quantidadeMinimaPacote = 4,
            decimal descontoPacotePercentual = 10m)
        {
            var psicologoId = Guid.NewGuid();
            var opcoes = new AgendaOptions
            {
                PsicologoId = psicologoId,
                TimeZone = "America/Sao_Paulo"
            };

            var psicologo = new Psicologo(psicologoId, "psi@teste.local", "agenda@teste.local");
            psicologo.AtualizarPerfil("Dra. Teste", "06/123456", "TCC", "Bio de teste", "Online");
            psicologo.DefinirSessoes(150m, 80m, new[] { 50, 60 }, 50, quantidadeMinimaPacote, descontoPacotePercentual);

            var paciente = new Paciente(
                Guid.NewGuid(),
                "Paciente Pacote",
                $"pacote-{Guid.NewGuid():N}@teste.local",
                "52998224725",
                "11999999999",
                new DateTime(1995, 5, 10, 0, 0, 0, DateTimeKind.Utc),
                "01001000",
                "Rua Teste, 100",
                "Contato Emergência",
                "11988888888",
                aceiteTermos: true,
                valorSessao: valorPaciente,
                duracaoMinutos: 50);

            if (tipoPaciente == TipoAtendimento.Social)
                paciente.DefinirCondicoesAtendimento(TipoAtendimento.Social, valorPaciente, 50, "admin@teste.local");

            await using var context = _banco.CriarContexto();
            context.Psicologos.Add(psicologo);
            context.Pacientes.Add(paciente);
            await context.SaveChangesAsync();

            return (psicologo, paciente, opcoes);
        }

        private static AgendarPacoteUseCase CriarAgendarPacote(
            ApplicationDbContext context,
            AgendaOptions opcoes,
            IEnumerable<DateTime> horariosLivres) =>
            new(
                new ConsultaRepository(context),
                new PacienteRepository(context),
                new FakeAgendaService(horariosLivres),
                new PsicologoAtual(new PsicologoRepository(context), opcoes));

        [Fact]
        public async Task Pacote_atingindo_minimo_aplica_desconto_para_padrao_e_social_e_confirma_todas_em_um_pix()
        {
            // Paciente com valor Social (R$ 80,00) também recebe o desconto do pacote (10% -> R$ 72,00/sessão)
            var (psicologo, paciente, opcoes) = await PrepararCenarioAsync(
                valorPaciente: 80m,
                tipoPaciente: TipoAtendimento.Social,
                quantidadeMinimaPacote: 4,
                descontoPacotePercentual: 10m);

            var baseUtc = DateTime.UtcNow.Date.AddDays(5).AddHours(13);
            var datas = new[]
            {
                baseUtc,
                baseUtc.AddDays(7),
                baseUtc.AddDays(14),
                baseUtc.AddDays(28) // Dentro dos 45 dias!
            };

            ResultadoAgendamentoPacote agendamento;
            await using (var context = _banco.CriarContexto())
            {
                agendamento = await CriarAgendarPacote(context, opcoes, datas)
                    .ExecutarAsync(paciente.Id, psicologo.Id, datas);
            }

            Assert.NotNull(agendamento.PacoteId);
            Assert.Equal(4, agendamento.Consultas.Count);
            Assert.Equal(80m, agendamento.ValorUnitarioOriginal);
            Assert.Equal(72m, agendamento.ValorUnitarioComDesconto);
            Assert.Equal(10m, agendamento.DescontoPercentual);
            Assert.Equal(288m, agendamento.ValorTotal);

            var pacoteId = agendamento.PacoteId!.Value;

            // Pagamento com valor menor que o total do pacote deve ser rejeitado
            await using (var context = _banco.CriarContexto())
            {
                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    CriarUseCase(context).ExecutarAsync(pacoteId, valorPago: 200m, moeda: "BRL"));
            }

            // Confirmação com valor integral confirma todas as 4 consultas e enfileira agenda + e-mail para cada uma
            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarUseCase(context).ExecutarAsync(pacoteId, valorPago: 288m, moeda: "BRL");
                Assert.Equal(ResultadoConfirmacao.Confirmada, res);
            }

            // Webhook duplicado é idempotente
            await using (var context = _banco.CriarContexto())
            {
                var repetido = await CriarUseCase(context).ExecutarAsync(pacoteId, valorPago: 288m, moeda: "BRL");
                Assert.Equal(ResultadoConfirmacao.JaProcessada, repetido);
            }

            await using (var context = _banco.CriarContexto())
            {
                var salvas = await context.Consultas.AsNoTracking().Where(c => c.PacoteId == pacoteId).ToListAsync();
                Assert.Equal(4, salvas.Count);
                Assert.All(salvas, c =>
                {
                    Assert.Equal(StatusConsulta.Confirmada, c.Status);
                    Assert.Equal(72m, c.Valor);
                    Assert.Equal(10m, c.DescontoPercentual);
                });

                foreach (var c in salvas)
                {
                    var tarefas = await TarefasAsync(_banco, c.Id);
                    Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.CriarEventoAgenda);
                    Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.EnviarEmailConfirmacao);
                }
            }
        }

        [Fact]
        public async Task Pacote_abaixo_do_minimo_nao_aplica_desconto_e_cancelar_pendente_libera_pacote_inteiro()
        {
            var (psicologo, paciente, opcoes) = await PrepararCenarioAsync(
                valorPaciente: 150m,
                quantidadeMinimaPacote: 4,
                descontoPacotePercentual: 15m);

            var baseUtc = DateTime.UtcNow.Date.AddDays(4).AddHours(14);
            var datas = new[] { baseUtc, baseUtc.AddDays(7) };

            ResultadoAgendamentoPacote agendamento;
            await using (var context = _banco.CriarContexto())
            {
                agendamento = await CriarAgendarPacote(context, opcoes, datas)
                    .ExecutarAsync(paciente.Id, psicologo.Id, datas);
            }

            Assert.NotNull(agendamento.PacoteId);
            Assert.Equal(0m, agendamento.DescontoPercentual);
            Assert.Equal(150m, agendamento.ValorUnitarioComDesconto);
            Assert.Equal(300m, agendamento.ValorTotal);

            // Um pacote pendente conta como apenas 1 reserva pendente no controle anti-hoarding
            await using (var context = _banco.CriarContexto())
            {
                var pendentes = await new ConsultaRepository(context).ContarPendentesAtivasDoPacienteAsync(paciente.Id, DateTime.UtcNow);
                Assert.Equal(1, pendentes);
            }

            // Cancelar 1 sessão pendente do pacote cancela todas as pendentes do mesmo pacote
            await using (var context = _banco.CriarContexto())
            {
                var cancelar = new CancelarConsultaUseCase(
                    new ConsultaRepository(context),
                    new TarefaRepository(context),
                    new PendenciaRepository(context),
                    new UnitOfWork(context),
                    opcoes);

                var res = await cancelar.ExecutarAsync(
                    agendamento.Consultas[0].Id,
                    paciente.Email,
                    "Mudei de ideia",
                    porAdmin: false,
                    pacienteIdEsperado: paciente.Id);

                Assert.True(res.Encontrada);
                Assert.False(res.EstavaPaga);
            }

            await using (var context = _banco.CriarContexto())
            {
                var salvas = await context.Consultas.AsNoTracking().Where(c => c.PacoteId == agendamento.PacoteId).ToListAsync();
                Assert.All(salvas, c => Assert.Equal(StatusConsulta.Cancelada, c.Status));
            }
        }

        [Fact]
        public async Task Cancelar_uma_sessao_paga_de_pacote_cancela_apenas_ela_e_mantem_demais_confirmadas()
        {
            var (psicologo, paciente, opcoes) = await PrepararCenarioAsync(
                valorPaciente: 200m,
                quantidadeMinimaPacote: 2,
                descontoPacotePercentual: 10m);

            var baseUtc = DateTime.UtcNow.Date.AddDays(5).AddHours(15);
            var datas = new[] { baseUtc, baseUtc.AddDays(7) };

            ResultadoAgendamentoPacote agendamento;
            await using (var context = _banco.CriarContexto())
            {
                agendamento = await CriarAgendarPacote(context, opcoes, datas)
                    .ExecutarAsync(paciente.Id, psicologo.Id, datas);
            }

            var pacoteId = agendamento.PacoteId!.Value;
            await using (var context = _banco.CriarContexto())
            {
                await CriarUseCase(context).ExecutarAsync(pacoteId, valorPago: 360m, moeda: "BRL");
            }

            // Cancela apenas a primeira sessão (com mais de 12h)
            await using (var context = _banco.CriarContexto())
            {
                var cancelar = new CancelarConsultaUseCase(
                    new ConsultaRepository(context),
                    new TarefaRepository(context),
                    new PendenciaRepository(context),
                    new UnitOfWork(context),
                    opcoes);

                var res = await cancelar.ExecutarAsync(
                    agendamento.Consultas[0].Id,
                    paciente.Email,
                    "Viagem",
                    porAdmin: false,
                    pacienteIdEsperado: paciente.Id);

                Assert.True(res.EstavaPaga);
            }

            var primeira = await RecarregarAsync(_banco, agendamento.Consultas[0].Id);
            var segunda = await RecarregarAsync(_banco, agendamento.Consultas[1].Id);
            Assert.Equal(StatusConsulta.Cancelada, primeira.Status);
            Assert.Equal(StatusConsulta.Confirmada, segunda.Status);
            Assert.Equal(180m, primeira.Valor);

            var pendencia = Assert.Single(await PendenciasAsync(_banco, primeira.Id));
            Assert.Equal(TipoPendencia.ConsultaCanceladaPaga, pendencia.Tipo);
            Assert.Contains("180,00", pendencia.Descricao);
        }

        [Fact]
        public async Task Pacote_valida_sobreposicao_horizonte_45_dias_e_limites_de_configuracao()
        {
            var (psicologo, paciente, opcoes) = await PrepararCenarioAsync(
                valorPaciente: 150m,
                quantidadeMinimaPacote: 2,
                descontoPacotePercentual: 10m);

            var baseUtc = DateTime.UtcNow.Date.AddDays(5).AddHours(14);

            // Sobreposição: 14:00 e 14:30 com sessão de 50 min
            await using (var context = _banco.CriarContexto())
            {
                var sobrepostos = new[] { baseUtc, baseUtc.AddMinutes(30) };
                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    CriarAgendarPacote(context, opcoes, sobrepostos).ExecutarAsync(paciente.Id, psicologo.Id, sobrepostos));
            }

            // Além de 45 dias
            await using (var context = _banco.CriarContexto())
            {
                var muitoDistante = new[] { DateTime.UtcNow.AddDays(46) };
                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    CriarAgendarPacote(context, opcoes, muitoDistante).ExecutarAsync(paciente.Id, psicologo.Id, muitoDistante));
            }

            // Validação de domínio ao configurar desconto inválido no Psicologo
            Assert.Throws<DomainValidationException>(() =>
                psicologo.DefinirSessoes(150m, 80m, new[] { 50 }, 50, quantidadeMinimaPacote: 1, descontoPacotePercentual: 10m));

            Assert.Throws<DomainValidationException>(() =>
                psicologo.DefinirSessoes(150m, 80m, new[] { 50 }, 50, quantidadeMinimaPacote: 4, descontoPacotePercentual: 60m));
        }

        [Fact]
        public async Task Duracao_escolhida_usa_valor_da_tabela_e_abaixo_de_50_min_nao_aplica_desconto_de_pacote()
        {
            var psicologoId = Guid.NewGuid();
            var opcoes = new AgendaOptions
            {
                PsicologoId = psicologoId,
                TimeZone = "America/Sao_Paulo"
            };

            var psicologo = new Psicologo(psicologoId, "psi-dur@teste.local", "agenda-dur@teste.local");
            psicologo.AtualizarPerfil("Dra. Durações", "06/654321", "TCC", "Bio", "Online");
            psicologo.DefinirSessoes(
                valorPadrao: 150m,
                valorSocial: 80m,
                duracoes: new[] { 30, 45, 50, 90 },
                duracaoPadrao: 50,
                quantidadeMinimaPacote: 4,
                descontoPacotePercentual: 10m,
                precosDuracao: new[]
                {
                    new PrecoDuracao(30, 100m, 60m),
                    new PrecoDuracao(45, 130m, 70m),
                    new PrecoDuracao(50, 150m, 80m),
                    new PrecoDuracao(90, 250m, 140m)
                });

            // Paciente Padrão com valor customizado de R$ 130 na duração padrão (50 min)
            var pacientePadrao = new Paciente(
                Guid.NewGuid(),
                "Paciente Duracoes",
                $"dur-{Guid.NewGuid():N}@teste.local",
                "52998224725",
                "11999999999",
                new DateTime(1992, 3, 15, 0, 0, 0, DateTimeKind.Utc),
                "01001000",
                "Rua Teste, 200",
                "Contato",
                "11988888888",
                aceiteTermos: true,
                valorSessao: 130m,
                duracaoMinutos: 50);

            await using (var context = _banco.CriarContexto())
            {
                context.Psicologos.Add(psicologo);
                context.Pacientes.Add(pacientePadrao);
                await context.SaveChangesAsync();
            }

            var baseUtc = DateTime.UtcNow.Date.AddDays(6).AddHours(13);
            var datas30 = new[] { baseUtc, baseUtc.AddDays(7), baseUtc.AddDays(14), baseUtc.AddDays(21) };

            // 1. Pacote de 4 sessões de 30 min: usa R$ 100,00 da tabela, mas SEM desconto (< 50 min)
            await using (var context = _banco.CriarContexto())
            {
                var res30 = await CriarAgendarPacote(context, opcoes, datas30)
                    .ExecutarAsync(pacientePadrao.Id, psicologoId, datas30, duracaoMinutos: 30);

                Assert.Equal(30, res30.DuracaoMinutos);
                Assert.Equal(100m, res30.ValorUnitarioOriginal);
                Assert.Equal(100m, res30.ValorUnitarioComDesconto);
                Assert.Equal(0m, res30.DescontoPercentual);
                Assert.Equal(400m, res30.ValorTotal);
                Assert.All(res30.Consultas, c =>
                {
                    Assert.Equal(30, c.DuracaoMinutos);
                    Assert.Equal(c.DataHora.AddMinutes(30), c.DataFim);
                });
            }

            // 2. Pacote de 4 sessões de 90 min: usa R$ 250,00 da tabela COM 10% de desconto (R$ 225,00/sessão)
            var datas90 = new[] { baseUtc.AddDays(1), baseUtc.AddDays(8), baseUtc.AddDays(15), baseUtc.AddDays(22) };
            await using (var context = _banco.CriarContexto())
            {
                var res90 = await CriarAgendarPacote(context, opcoes, datas90)
                    .ExecutarAsync(pacientePadrao.Id, psicologoId, datas90, duracaoMinutos: 90);

                Assert.Equal(90, res90.DuracaoMinutos);
                Assert.Equal(250m, res90.ValorUnitarioOriginal);
                Assert.Equal(225m, res90.ValorUnitarioComDesconto);
                Assert.Equal(10m, res90.DescontoPercentual);
                Assert.Equal(900m, res90.ValorTotal);
                Assert.All(res90.Consultas, c =>
                {
                    Assert.Equal(90, c.DuracaoMinutos);
                    Assert.Equal(c.DataHora.AddMinutes(90), c.DataFim);
                });
            }

            // 3. Consulta avulsa de 50 min preserva o valor customizado do paciente (R$ 130) e rejeita duração não oferecida (120)
            await using (var context = _banco.CriarContexto())
            {
                var psicologoRecarregado = await new PsicologoRepository(context).ObterPorIdAsync(psicologoId);
                Assert.NotNull(psicologoRecarregado);
                Assert.Equal(130m, psicologoRecarregado!.ObterValorParaDuracao(pacientePadrao, 50));
                Assert.Equal(130m, psicologoRecarregado.ObterValorParaDuracao(pacientePadrao, 45));
                Assert.Equal(0m, psicologoRecarregado.CalcularDescontoPacote(4, 45));
                Assert.Equal(10m, psicologoRecarregado.CalcularDescontoPacote(4, 50));
                Assert.Throws<DomainValidationException>(() => psicologoRecarregado.ObterValorParaDuracao(pacientePadrao, 120));
            }

            // 4. Paciente Social também segue a mesma regra: < 50 min sem desconto (R$ 60), >= 50 min com desconto (R$ 140 -> R$ 126)
            var pacienteSocial = new Paciente(
                Guid.NewGuid(),
                "Paciente Social Duracoes",
                $"dur-social-{Guid.NewGuid():N}@teste.local",
                "52998224725",
                "11999999999",
                new DateTime(1994, 8, 20, 0, 0, 0, DateTimeKind.Utc),
                "01001000",
                "Rua Social, 50",
                "Contato",
                "11988888888",
                aceiteTermos: true,
                valorSessao: 80m,
                duracaoMinutos: 50);
            pacienteSocial.DefinirCondicoesAtendimento(TipoAtendimento.Social, 80m, 50, "admin@teste.local");

            await using (var context = _banco.CriarContexto())
            {
                context.Pacientes.Add(pacienteSocial);
                await context.SaveChangesAsync();
            }

            var datasSocial30 = new[] { baseUtc.AddDays(2), baseUtc.AddDays(9), baseUtc.AddDays(16), baseUtc.AddDays(23) };
            await using (var context = _banco.CriarContexto())
            {
                var resSocial30 = await CriarAgendarPacote(context, opcoes, datasSocial30)
                    .ExecutarAsync(pacienteSocial.Id, psicologoId, datasSocial30, duracaoMinutos: 30);

                Assert.Equal(60m, resSocial30.ValorUnitarioOriginal);
                Assert.Equal(60m, resSocial30.ValorUnitarioComDesconto);
                Assert.Equal(0m, resSocial30.DescontoPercentual);
                Assert.Equal(240m, resSocial30.ValorTotal);
            }

            var datasSocial90 = new[] { baseUtc.AddDays(3), baseUtc.AddDays(10), baseUtc.AddDays(17), baseUtc.AddDays(24) };
            await using (var context = _banco.CriarContexto())
            {
                var resSocial90 = await CriarAgendarPacote(context, opcoes, datasSocial90)
                    .ExecutarAsync(pacienteSocial.Id, psicologoId, datasSocial90, duracaoMinutos: 90);

                Assert.Equal(140m, resSocial90.ValorUnitarioOriginal);
                Assert.Equal(126m, resSocial90.ValorUnitarioComDesconto);
                Assert.Equal(10m, resSocial90.DescontoPercentual);
                Assert.Equal(504m, resSocial90.ValorTotal);
            }

            // 5. Atualizar a tabela de preços e desconto uma segunda vez no banco não deve falhar por índice único
            await using (var context = _banco.CriarContexto())
            {
                var repo = new PsicologoRepository(context);
                var p = await repo.ObterPorIdAsync(psicologoId);
                Assert.NotNull(p);
                p!.DefinirSessoes(
                    valorPadrao: 160m,
                    valorSocial: 85m,
                    duracoes: new[] { 30, 50, 90 },
                    duracaoPadrao: 50,
                    quantidadeMinimaPacote: 3,
                    descontoPacotePercentual: 15m,
                    precosDuracao: new[]
                    {
                        new PrecoDuracao(30, 110m, 65m),
                        new PrecoDuracao(50, 160m, 85m),
                        new PrecoDuracao(90, 260m, 150m)
                    });
                await repo.AtualizarAsync(p);
            }

            await using (var context = _banco.CriarContexto())
            {
                var p = await new PsicologoRepository(context).ObterPorIdAsync(psicologoId);
                Assert.NotNull(p);
                Assert.Equal(3, p!.QuantidadeMinimaPacote);
                Assert.Equal(15m, p.DescontoPacotePercentual);
                Assert.Equal(3, p.PrecosDuracao.Count);
                Assert.Equal(110m, p.PrecosDuracao.Single(x => x.DuracaoMinutos == 30).ValorPadrao);
            }
        }
    }
}
