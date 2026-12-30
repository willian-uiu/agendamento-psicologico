using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class AlterarStatusPagamentoManualTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();

        public AlterarStatusPagamentoManualTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        [Fact]
        public async Task ConfirmarManual_com_notificacao_confirma_enfileira_agenda_e_entra_no_faturamento_com_data_customizada()
        {
            var pacienteId = Guid.NewGuid();
            await InserirPacienteAsync(pacienteId, "Ana Maria", "52998224725");
            var dataSessao = DateTime.UtcNow.AddDays(1);
            var consulta = await InserirAsync(_banco, new Consulta(pacienteId, "Ana Maria", "ana@t.local", _psicologoId, dataSessao, 200m, 50));

            var pagoOntem = DateTime.UtcNow.AddDays(-1);
            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ConfirmarAsync(
                    consulta.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.PixManual, pagoOntem, "Pago no Pix direto", NotificarEAgenda: true, AplicarAoPacote: false),
                    "psi@consultorio.local");

                Assert.True(res.Encontrada);
                Assert.Equal(1, res.QuantidadeConfirmada);
                Assert.Equal(0, res.QuantidadeAguardandoRemarcacao);
            }

            var salva = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(StatusConsulta.Confirmada, salva.Status);
            Assert.Equal(FormaPagamento.PixManual, salva.FormaPagamento);
            Assert.Equal("psi@consultorio.local", salva.PagamentoAlteradoManualmentePor);
            Assert.Equal("Pago no Pix direto", salva.ObservacaoPagamento);
            Assert.Equal(
                new[] { TipoTarefa.CriarEventoAgenda, TipoTarefa.EnviarEmailConfirmacao },
                (await TarefasAsync(_banco, consulta.Id)).Select(t => t.Tipo).Order());

            // Aparece no faturamento / Receita Saúde com a data de pagamento customizada
            await using (var ctx = _banco.CriarContexto())
            {
                var fat = await CriarFaturamentoUseCase(ctx).ExecutarAsync(_psicologoId, PeriodoFaturamento.Mes);
                Assert.Equal(200m, fat.Total);
                Assert.Single(fat.Detalhes);
                Assert.Equal(consulta.Id, fat.Detalhes[0].ConsultaId);
            }
        }

        [Fact]
        public async Task ConfirmarManual_sem_notificacao_nao_enfileira_google_agenda_nem_email()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha()));

            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ConfirmarAsync(
                    consulta.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.DinheiroTransferencia, null, "Acerto presencial", NotificarEAgenda: false, AplicarAoPacote: false),
                    "psi@consultorio.local");

                Assert.Equal(1, res.QuantidadeConfirmada);
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            Assert.Empty(await TarefasAsync(_banco, consulta.Id));
        }

        [Fact]
        public async Task ConfirmarManual_expirada_com_horario_ocupado_vira_AguardandoRemarcacao_e_abre_pendencia()
        {
            var expirada = await InserirExpiradaAsync(_banco, _psicologoId, Amanha());
            await InserirAsync(_banco, NovaConsulta(_psicologoId, Amanha().AddMinutes(20)));

            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ConfirmarAsync(
                    expirada.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.PixManual, null, "Pagou depois", true, false),
                    "psi@consultorio.local");

                Assert.Equal(0, res.QuantidadeConfirmada);
                Assert.Equal(1, res.QuantidadeAguardandoRemarcacao);
                Assert.Equal("AguardandoRemarcacao", res.StatusFinal);
            }

            Assert.Equal(StatusConsulta.AguardandoRemarcacao, (await RecarregarAsync(_banco, expirada.Id)).Status);
            Assert.Single(await PendenciasAsync(_banco, expirada.Id));
        }

        [Fact]
        public async Task ConfirmarManual_consulta_passada_entra_no_faturamento_sem_criar_evento_retroativo()
        {
            var pacienteId = Guid.NewGuid();
            await InserirPacienteAsync(pacienteId, "Carlos", "11144477735");
            var consulta = await InserirAsync(_banco, new Consulta(pacienteId, "Carlos", "c@t.local", _psicologoId, Amanha(), 180m, 50));

            // Move a consulta para ontem (passado) e marca expirada
            var ontem = DateTime.UtcNow.AddDays(-1);
            await using (var ctx = _banco.CriarContexto())
                await ctx.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Consultas" SET "DataHora" = {ontem}, "DataFim" = {ontem.AddMinutes(50)}, "Status" = {(int)StatusConsulta.Cancelada} WHERE "Id" = {consulta.Id}""");

            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ConfirmarAsync(
                    consulta.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.CartaoManual, ontem, "Maquininha", NotificarEAgenda: true, AplicarAoPacote: false),
                    "psi@consultorio.local");

                Assert.Equal(1, res.QuantidadeConfirmada);
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
            Assert.Empty(await TarefasAsync(_banco, consulta.Id)); // Não cria evento no passado

            await using (var ctx = _banco.CriarContexto())
            {
                var fat = await CriarFaturamentoUseCase(ctx).ExecutarAsync(_psicologoId, PeriodoFaturamento.Mes);
                Assert.Equal(180m, fat.Total);
            }
        }

        [Fact]
        public async Task ConfirmarManual_pacote_respeita_flag_aplicarAoPacote()
        {
            var pacoteId = Guid.NewGuid();
            var c1 = await InserirAsync(_banco, new Consulta(Guid.NewGuid(), "Lia", "l@t.local", _psicologoId, Amanha(), 135m, 50, pacoteId, 10m));
            var c2 = await InserirAsync(_banco, new Consulta(c1.PacienteId, "Lia", "l@t.local", _psicologoId, Amanha().AddDays(7), 135m, 50, pacoteId, 10m));

            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ConfirmarAsync(
                    c1.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.PixManual, null, "Pacote pago por fora", false, AplicarAoPacote: true),
                    "psi@consultorio.local");

                Assert.Equal(2, res.QuantidadeConfirmada);
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, c1.Id)).Status);
            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, c2.Id)).Status);
        }

        [Fact]
        public async Task ConfirmarManual_pacote_com_aplicarAoPacote_false_confirma_apenas_sessao_alvo()
        {
            var pacoteId = Guid.NewGuid();
            var c1 = await InserirAsync(_banco, new Consulta(Guid.NewGuid(), "Lia", "l@t.local", _psicologoId, Amanha(), 135m, 50, pacoteId, 10m));
            var c2 = await InserirAsync(_banco, new Consulta(c1.PacienteId, "Lia", "l@t.local", _psicologoId, Amanha().AddDays(7), 135m, 50, pacoteId, 10m));

            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ConfirmarAsync(
                    c1.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.PixManual, null, "Apenas 1ª sessão", false, AplicarAoPacote: false),
                    "psi@consultorio.local");

                Assert.Equal(1, res.QuantidadeConfirmada);
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, c1.Id)).Status);
            Assert.Equal(StatusConsulta.Pendente, (await RecarregarAsync(_banco, c2.Id)).Status);
        }

        [Fact]
        public async Task ReverterParaPendente_remove_do_faturamento_enfileira_remocao_agenda_e_nao_expira_no_job()
        {
            var pacienteId = Guid.NewGuid();
            await InserirPacienteAsync(pacienteId, "Bia", "52998224725");
            var consulta = await InserirAsync(_banco, new Consulta(pacienteId, "Bia", "b@t.local", _psicologoId, Amanha(), 160m, 50));

            // Confirma primeiro
            await using (var ctx = _banco.CriarContexto())
                await CriarUseCase(ctx).ConfirmarAsync(
                    consulta.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.PixManual, null, null, false, false),
                    "psi@consultorio.local");

            // Simula que o ExpiraEm original já tinha vencido há 2h
            await using (var ctx = _banco.CriarContexto())
                await ctx.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Consultas" SET "ExpiraEm" = {DateTime.UtcNow.AddHours(-2)} WHERE "Id" = {consulta.Id}""");

            // Reverte para Pendente
            await using (var ctx = _banco.CriarContexto())
            {
                var res = await CriarUseCase(ctx).ReverterParaPendenteAsync(consulta.Id, "psi@consultorio.local", "Marcada paga por engano");
                Assert.True(res.Encontrada);
                Assert.True(res.NovoExpiraEm > DateTime.UtcNow.AddHours(23));
            }

            var revertida = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(StatusConsulta.Pendente, revertida.Status);
            Assert.Null(revertida.PagoEm);
            Assert.Equal(FormaPagamento.NaoInformada, revertida.FormaPagamento);
            Assert.Contains(await TarefasAsync(_banco, consulta.Id), t => t.Tipo == TipoTarefa.RemoverEventoAgenda);

            // Job de expiração rodando logo depois NÃO cancela a consulta revertida
            await using (var ctx = _banco.CriarContexto())
                await new ConsultaRepository(ctx).ExpirarPendentesVencidasAsync(DateTime.UtcNow);
            Assert.Equal(StatusConsulta.Pendente, (await RecarregarAsync(_banco, consulta.Id)).Status);

            // Saiu imediatamente do faturamento / Receita Saúde
            await using (var ctx = _banco.CriarContexto())
            {
                var fat = await CriarFaturamentoUseCase(ctx).ExecutarAsync(_psicologoId, PeriodoFaturamento.Mes);
                Assert.Equal(0m, fat.Total);
                Assert.Empty(fat.Detalhes);
            }
        }

        [Fact]
        public async Task EstornarPassada_remove_consulta_paga_passada_do_faturamento_e_listarPendentes_filtra_ativas()
        {
            var pacienteId = Guid.NewGuid();
            await InserirPacienteAsync(pacienteId, "Pedro", "52998224725");
            var passada = await InserirAsync(_banco, new Consulta(pacienteId, "Pedro", "p@t.local", _psicologoId, Amanha(), 150m, 50));
            var pendenteAtiva = await InserirAsync(_banco, new Consulta(pacienteId, "Pedro", "p@t.local", _psicologoId, Amanha().AddDays(2), 150m, 50));
            await InserirAsync(_banco, new Consulta(pacienteId, "Pedro", "p@t.local", _psicologoId, Amanha().AddDays(3), 150m, 50, expiraEm: DateTime.UtcNow.AddMinutes(-10)));

            // Confirma a primeira e move para o passado
            await using (var ctx = _banco.CriarContexto())
                await CriarUseCase(ctx).ConfirmarAsync(
                    passada.Id,
                    new ConfirmarPagamentoManualInput(FormaPagamento.Pix, null, null, false, false),
                    "psi@consultorio.local");

            var ontem = DateTime.UtcNow.AddDays(-1);
            await using (var ctx = _banco.CriarContexto())
                await ctx.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Consultas" SET "DataHora" = {ontem}, "DataFim" = {ontem.AddMinutes(50)} WHERE "Id" = {passada.Id}""");

            // Estorna passada
            await using (var ctx = _banco.CriarContexto())
            {
                var ok = await CriarUseCase(ctx).EstornarPassadaAsync(passada.Id, "psi@consultorio.local", "Estorno integral acordado");
                Assert.True(ok);
            }

            Assert.Equal(StatusConsulta.Cancelada, (await RecarregarAsync(_banco, passada.Id)).Status);
            await using (var ctx = _banco.CriarContexto())
            {
                var fat = await CriarFaturamentoUseCase(ctx).ExecutarAsync(_psicologoId, PeriodoFaturamento.Mes);
                Assert.Equal(0m, fat.Total);

                var pendentes = await CriarUseCase(ctx).ListarPendentesAtivasAsync(_psicologoId);
                Assert.Single(pendentes);
                Assert.Equal(pendenteAtiva.Id, pendentes[0].ConsultaId);
            }
        }

        private async Task InserirPacienteAsync(Guid pacienteId, string nome, string cpf)
        {
            await using var ctx = _banco.CriarContexto();
            ctx.Pacientes.Add(new Paciente(
                pacienteId, nome, "p@t.local", cpf, "83999999999",
                new DateTime(1995, 5, 10, 0, 0, 0, DateTimeKind.Utc),
                "58000-000", "Rua Teste, 10", "Contato", "83988888888", true, 150m, 50));
            await ctx.SaveChangesAsync();
        }

        private static AlterarStatusPagamentoManualUseCase CriarUseCase(ApplicationDbContext ctx) =>
            new(new ConsultaRepository(ctx), new TarefaRepository(ctx), new PendenciaRepository(ctx), new UnitOfWork(ctx));

        private static ObterFaturamentoUseCase CriarFaturamentoUseCase(ApplicationDbContext ctx) =>
            new(new ConsultaRepository(ctx), new PacienteRepository(ctx), new AgendaOptions());
    }
}
