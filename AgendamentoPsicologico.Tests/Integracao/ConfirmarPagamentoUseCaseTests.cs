using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class ConfirmarPagamentoUseCaseTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();

        public ConfirmarPagamentoUseCaseTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        [Fact]
        public async Task Pendente_paga_vira_confirmada_e_enfileira_agenda_e_email()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using (var context = _banco.CriarContexto())
                Assert.Equal(ResultadoConfirmacao.Confirmada, await CriarUseCase(context).ExecutarAsync(consulta.Id));

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            var tarefas = await TarefasAsync(_banco, consulta.Id);
            Assert.Equal(
                new[] { TipoTarefa.CriarEventoAgenda, TipoTarefa.EnviarEmailConfirmacao },
                tarefas.Select(t => t.Tipo).Order());
            Assert.All(tarefas, t => Assert.Equal(StatusTarefa.Pendente, t.Status));
            Assert.Empty(await PendenciasAsync(_banco, consulta.Id));
        }

        [Fact]
        public async Task Webhook_repetido_e_ignorado_sem_duplicar_tarefas()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using (var context = _banco.CriarContexto())
                await CriarUseCase(context).ExecutarAsync(consulta.Id);
            await using (var context = _banco.CriarContexto())
                Assert.Equal(ResultadoConfirmacao.JaProcessada, await CriarUseCase(context).ExecutarAsync(consulta.Id));

            Assert.Equal(2, (await TarefasAsync(_banco, consulta.Id)).Count);
        }

        [Fact]
        public async Task Pagamento_tardio_com_horario_livre_reativa_a_consulta()
        {
            var consulta = await InserirExpiradaAsync(_banco, _psicologoId, Amanha());

            await using (var context = _banco.CriarContexto())
                Assert.Equal(ResultadoConfirmacao.ReativadaAposExpiracao, await CriarUseCase(context).ExecutarAsync(consulta.Id));

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            Assert.Equal(
                new[] { TipoTarefa.CriarEventoAgenda, TipoTarefa.EnviarEmailConfirmacao },
                (await TarefasAsync(_banco, consulta.Id)).Select(t => t.Tipo).Order());
            Assert.Empty(await PendenciasAsync(_banco, consulta.Id));
        }

        [Fact]
        public async Task Pagamento_tardio_com_horario_ocupado_aguarda_remarcacao_e_abre_pendencia()
        {
            var expirada = await InserirExpiradaAsync(_banco, _psicologoId, Amanha());
            // Outro paciente pegou o mesmo horário (sobreposição parcial) depois da expiração
            await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha().AddMinutes(30)));

            await using (var context = _banco.CriarContexto())
                Assert.Equal(ResultadoConfirmacao.AguardandoRemarcacao, await CriarUseCase(context).ExecutarAsync(expirada.Id));

            AssertAguardandoRemarcacaoComPendencia(
                await RecarregarAsync(_banco, expirada.Id),
                await PendenciasAsync(_banco, expirada.Id),
                await TarefasAsync(_banco, expirada.Id));
        }

        [Fact]
        public async Task Pagamento_tardio_de_consulta_ja_passada_aguarda_remarcacao()
        {
            // O construtor exige data futura; a consulta "passa" ao gravar uma data antiga direto no banco
            var consulta = await InserirExpiradaAsync(_banco, _psicologoId, Amanha());
            await using (var context = _banco.CriarContexto())
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Consultas" SET "DataHora" = {DateTime.UtcNow.AddDays(-1)}, "DataFim" = {DateTime.UtcNow.AddDays(-1).AddMinutes(50)} WHERE "Id" = {consulta.Id}""");

            await using (var context = _banco.CriarContexto())
                Assert.Equal(ResultadoConfirmacao.AguardandoRemarcacao, await CriarUseCase(context).ExecutarAsync(consulta.Id));

            Assert.Equal(StatusConsulta.AguardandoRemarcacao, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        [Fact]
        public async Task Pagamento_tardio_perde_corrida_pelo_horario_e_aguarda_remarcacao()
        {
            var expirada = await InserirExpiradaAsync(_banco, _psicologoId, Amanha());

            // A checagem vê o horário livre; antes do SaveChanges outro paciente grava no mesmo intervalo
            // e a EXCLUDE constraint barra a reativação
            await using (var context = _banco.CriarContexto())
            {
                var corrida = new ConsultaRepositoryComCorrida(new ConsultaRepository(context),
                    () => InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha())));

                Assert.Equal(ResultadoConfirmacao.AguardandoRemarcacao, await CriarUseCase(context, corrida).ExecutarAsync(expirada.Id));
            }

            var tarefas = await TarefasAsync(_banco, expirada.Id);
            AssertAguardandoRemarcacaoComPendencia(
                await RecarregarAsync(_banco, expirada.Id),
                await PendenciasAsync(_banco, expirada.Id),
                tarefas);
            // As tarefas de confirmação da tentativa descartada não podem ter sido gravadas
            Assert.DoesNotContain(tarefas, t => t.Tipo is TipoTarefa.CriarEventoAgenda or TipoTarefa.EnviarEmailConfirmacao);
        }

        [Fact]
        public async Task Rejeita_pagamento_com_valor_inferior_ao_da_consulta()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using (var context = _banco.CriarContexto())
                await Assert.ThrowsAsync<AgendamentoPsicologico.Agendamentos.Domain.Exceptions.DomainValidationException>(
                    () => CriarUseCase(context).ExecutarAsync(consulta.Id, valorPago: 1.00m, moeda: "BRL"));

            Assert.Equal(StatusConsulta.Pendente, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        [Fact]
        public async Task Rejeita_pagamento_com_moeda_diferente_de_BRL()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using (var context = _banco.CriarContexto())
                await Assert.ThrowsAsync<AgendamentoPsicologico.Agendamentos.Domain.Exceptions.DomainValidationException>(
                    () => CriarUseCase(context).ExecutarAsync(consulta.Id, valorPago: consulta.Valor, moeda: "USD"));

            Assert.Equal(StatusConsulta.Pendente, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        private static void AssertAguardandoRemarcacaoComPendencia(Consulta consulta, List<Pendencia> pendencias, List<Tarefa> tarefas)
        {
            Assert.Equal(StatusConsulta.AguardandoRemarcacao, consulta.Status);

            var pendencia = Assert.Single(pendencias);
            Assert.Equal(TipoPendencia.PagaSemHorario, pendencia.Tipo);
            Assert.True(pendencia.Aberta);
            Assert.Contains("150,00", pendencia.Descricao);

            Assert.Equal(2, tarefas.Count);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.EnviarEmailPagamentoSemHorario);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.AvisarPsicologoPendencia && t.PendenciaId == pendencia.Id);
        }
    }
}
