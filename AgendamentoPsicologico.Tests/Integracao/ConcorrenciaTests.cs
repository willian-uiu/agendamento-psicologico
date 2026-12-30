using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class ConcorrenciaTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();

        public ConcorrenciaTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        // ---- xmin (concorrência otimista) ----

        [Fact]
        public async Task Gravar_consulta_com_versao_desatualizada_gera_conflito()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using var contextA = _banco.CriarContexto();
            await using var contextB = _banco.CriarContexto();
            var vistaA = await contextA.Consultas.SingleAsync(c => c.Id == consulta.Id);
            var vistaB = await contextB.Consultas.SingleAsync(c => c.Id == consulta.Id);

            vistaA.Expirar();
            await new UnitOfWork(contextA).SalvarAsync();

            vistaB.RegistrarPagamento();
            await Assert.ThrowsAsync<ConflitoConcorrenciaException>(() => new UnitOfWork(contextB).SalvarAsync());
            Assert.Equal(StatusConsulta.Cancelada, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        [Fact]
        public async Task Pagamento_sobre_leitura_desatualizada_reprocessa_com_o_estado_atual()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using var context = _banco.CriarContexto();
            // Entidade fica rastreada como Pendente; o use case vai partir desse estado velho
            await context.Consultas.SingleAsync(c => c.Id == consulta.Id);

            await using (var job = _banco.CriarContexto())
            {
                (await job.Consultas.SingleAsync(c => c.Id == consulta.Id)).Expirar();
                await job.SaveChangesAsync();
            }

            // 1ª tentativa: Pendente -> Paga esbarra no xmin. 2ª: relê Cancelada e trata como pagamento tardio
            Assert.Equal(ResultadoConfirmacao.ReativadaAposExpiracao, await CriarUseCase(context).ExecutarAsync(consulta.Id));
            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            Assert.Equal(2, (await TarefasAsync(_banco, consulta.Id)).Count);
        }

        [Fact]
        public async Task Webhooks_simultaneos_confirmam_uma_unica_vez()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            var resultados = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
            {
                await using var context = _banco.CriarContexto();
                return await CriarUseCase(context).ExecutarAsync(consulta.Id);
            })));

            Assert.Single(resultados, r => r == ResultadoConfirmacao.Confirmada);
            Assert.All(resultados.Where(r => r != ResultadoConfirmacao.Confirmada), r => Assert.Equal(ResultadoConfirmacao.JaProcessada, r));
            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            Assert.Equal(2, (await TarefasAsync(_banco, consulta.Id)).Count);
        }

        [Fact]
        public async Task Webhook_e_job_de_expiracao_simultaneos_nunca_perdem_o_pagamento()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));
            await using (var context = _banco.CriarContexto())
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Consultas" SET "ExpiraEm" = {DateTime.UtcNow.AddMinutes(-1)} WHERE "Id" = {consulta.Id}""");

            var pagamento = Task.Run(async () =>
            {
                await using var context = _banco.CriarContexto();
                return await CriarUseCase(context).ExecutarAsync(consulta.Id);
            });
            var expiracao = Task.Run(async () =>
            {
                await using var context = _banco.CriarContexto();
                try { await new ConsultaRepository(context).ExpirarPendentesVencidasAsync(DateTime.UtcNow); }
                catch (DbUpdateConcurrencyException) { } // o job perdeu a corrida: o pagamento já gravou
            });
            await Task.WhenAll(pagamento, expiracao);

            // Quem vencer, a consulta termina confirmada (direto ou reativada) e com as tarefas uma única vez
            Assert.Contains(await pagamento, new[] { ResultadoConfirmacao.Confirmada, ResultadoConfirmacao.ReativadaAposExpiracao });
            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            Assert.Equal(2, (await TarefasAsync(_banco, consulta.Id)).Count);
        }

        // ---- EXCLUDE USING gist (sem sobreposição de horários) ----

        [Fact]
        public async Task Agendamentos_simultaneos_no_mesmo_horario_gravam_so_um()
        {
            var resultados = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => Task.Run(async () =>
            {
                await using var context = _banco.CriarContexto();
                try
                {
                    // Intervalos diferentes, mas sobrepostos (10:00-10:50 e 10:20-11:10)
                    await new ConsultaRepository(context).SalvarAsync(NovaConsulta(_psicologoId, Amanha().AddMinutes(20 * i)));
                    return true;
                }
                catch (HorarioIndisponivelException)
                {
                    return false;
                }
            })));

            Assert.Single(resultados, gravou => gravou);
            Assert.Equal(1, await ContarConsultasAsync());
        }

        [Fact]
        public async Task Horarios_encostados_nao_conflitam()
        {
            await using var context = _banco.CriarContexto();
            var repositorio = new ConsultaRepository(context);

            await repositorio.SalvarAsync(NovaConsulta(_psicologoId, Amanha(), duracaoMinutos: 60));
            await repositorio.SalvarAsync(NovaConsulta(_psicologoId, Amanha().AddHours(1)));

            Assert.Equal(2, await ContarConsultasAsync());
        }

        [Fact]
        public async Task Mesmo_horario_de_outro_psicologo_nao_conflita()
        {
            await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));
            await InserirAsync(_banco, NovaConsulta(Guid.NewGuid(), Amanha()));

            Assert.Equal(1, await ContarConsultasAsync());
        }

        [Fact]
        public async Task Cancelada_e_aguardando_remarcacao_liberam_o_horario()
        {
            await InserirExpiradaAsync(_banco, _psicologoId, Amanha());
            await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()), c => { c.Expirar(); c.MarcarAguardandoRemarcacao(); });

            await using var context = _banco.CriarContexto();
            await new ConsultaRepository(context).SalvarAsync(NovaConsulta(_psicologoId, Amanha()));

            Assert.Equal(3, await ContarConsultasAsync());
        }

        [Fact]
        public async Task Reativar_consulta_em_horario_ocupado_e_barrado_pelo_banco()
        {
            var expirada = await InserirExpiradaAsync(_banco, _psicologoId, Amanha());
            await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using var context = _banco.CriarContexto();
            (await context.Consultas.SingleAsync(c => c.Id == expirada.Id)).ReativarAposPagamentoTardio();

            await Assert.ThrowsAsync<HorarioIndisponivelException>(() => new UnitOfWork(context).SalvarAsync());
        }

        private async Task<int> ContarConsultasAsync()
        {
            await using var context = _banco.CriarContexto();
            return await context.Consultas.CountAsync(c => c.PsicologoId == _psicologoId);
        }
    }
}
