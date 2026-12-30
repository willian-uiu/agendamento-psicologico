using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class CancelarConsultaTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();
        private static readonly AgendaOptions AgendaPadrao = new() { TimeZone = "America/Sao_Paulo" };

        public CancelarConsultaTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        private static CancelarConsultaUseCase CriarCancelarUseCase(ApplicationDbContext context) =>
            new(new ConsultaRepository(context), new TarefaRepository(context), new PendenciaRepository(context), new UnitOfWork(context), AgendaPadrao);

        [Fact]
        public async Task Paciente_cancela_consulta_confirmada_com_mais_de_12h_enfileira_remocao_email_e_abre_pendencia()
        {
            var dataFutura = DateTime.UtcNow.AddHours(15);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, dataFutura), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarCancelarUseCase(context).ExecutarAsync(
                    consulta.Id, "paciente@teste.local", "Imprevisto no trabalho", porAdmin: false, pacienteIdEsperado: consulta.PacienteId);

                Assert.True(res.Encontrada);
                Assert.True(res.EstavaPaga);
            }

            var atualizada = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(StatusConsulta.Cancelada, atualizada.Status);
            Assert.Equal("paciente@teste.local", atualizada.CanceladaPor);
            Assert.Equal("Imprevisto no trabalho", atualizada.MotivoCancelamento);
            Assert.NotNull(atualizada.CanceladaEm);
            Assert.True(atualizada.EhCancelamentoExplicito);

            var pendencia = Assert.Single(await PendenciasAsync(_banco, consulta.Id));
            Assert.Equal(TipoPendencia.ConsultaCanceladaPaga, pendencia.Tipo);
            Assert.True(pendencia.Aberta);
            Assert.Contains("Imprevisto no trabalho", pendencia.Descricao);

            var tarefas = await TarefasAsync(_banco, consulta.Id);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.RemoverEventoAgenda);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.EnviarEmailCancelamento);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.AvisarPsicologoPendencia && t.PendenciaId == pendencia.Id);
        }

        [Fact]
        public async Task Cancelar_consulta_confirmada_e_processar_fila_remove_evento_do_google_agenda()
        {
            var agendaComPsicologo = new AgendaOptions { PsicologoId = _psicologoId, TimeZone = "America/Sao_Paulo" };
            var psicologo = new Psicologo(_psicologoId, "psicologa@teste.local", "agenda@teste.local");
            await using (var context = _banco.CriarContexto())
            {
                context.Psicologos.Add(psicologo);
                await context.SaveChangesAsync();
            }

            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, DateTime.UtcNow.AddHours(14)), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarCancelarUseCase(context).ExecutarAsync(
                    consulta.Id, "paciente@teste.local", "Compromisso pessoal", porAdmin: false, pacienteIdEsperado: consulta.PacienteId);
                Assert.True(res.Encontrada);
                Assert.True(res.EstavaPaga);
            }

            var calendarFake = new FakeCalendarService();
            var emailFake = new FakeEmailService();

            await using (var context = _banco.CriarContexto())
            {
                var psicologoAtual = new PsicologoAtual(new PsicologoRepository(context), agendaComPsicologo);
                var processador = new ProcessarTarefasUseCase(
                    new TarefaRepository(context),
                    new PendenciaRepository(context),
                    new ConsultaRepository(context),
                    calendarFake,
                    emailFake,
                    psicologoAtual,
                    new UnitOfWork(context),
                    agendaComPsicologo);

                var totalProcessadas = 0;
                int lote;
                while ((lote = await processador.ExecutarAsync()) > 0)
                    totalProcessadas += lote;
                Assert.True(totalProcessadas >= 3);
            }

            Assert.Contains(consulta.Id, calendarFake.Removidas);
            Assert.Contains(consulta.Id, emailFake.CancelamentosEnviados);

            var tarefas = await TarefasAsync(_banco, consulta.Id);
            Assert.All(tarefas, t => Assert.NotNull(t.ConcluidaEm));
        }

        [Fact]
        public async Task Paciente_nao_pode_cancelar_consulta_confirmada_com_menos_de_12h()
        {
            var daquiA11h = DateTime.UtcNow.AddHours(11);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, daquiA11h), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using (var context = _banco.CriarContexto())
            {
                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    CriarCancelarUseCase(context).ExecutarAsync(
                        consulta.Id, "paciente@teste.local", null, porAdmin: false, pacienteIdEsperado: consulta.PacienteId));
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        [Fact]
        public async Task Paciente_nao_pode_cancelar_consulta_de_outro_paciente_anti_idor()
        {
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, DateTime.UtcNow.AddDays(3)), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarCancelarUseCase(context).ExecutarAsync(
                    consulta.Id, "invasor@teste.local", null, porAdmin: false, pacienteIdEsperado: Guid.NewGuid());

                Assert.False(res.Encontrada);
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        [Fact]
        public async Task Admin_pode_cancelar_mesmo_com_menos_de_12h_e_horario_e_liberado()
        {
            var daquiA4h = DateTime.UtcNow.AddHours(4);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, daquiA4h), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarCancelarUseCase(context).ExecutarAsync(
                    consulta.Id, "psicologa@teste.local", "Emergência médica", porAdmin: true);

                Assert.True(res.Encontrada);
                Assert.True(res.EstavaPaga);
            }

            var atualizada = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(StatusConsulta.Cancelada, atualizada.Status);
            Assert.Equal("psicologa@teste.local", atualizada.CanceladaPor);

            // Horário ficou livre para outro agendamento
            await using (var context = _banco.CriarContexto())
            {
                var ocupado = await new ConsultaRepository(context).ExisteConsultaNoHorarioAsync(_psicologoId, daquiA4h, daquiA4h.AddMinutes(50));
                Assert.False(ocupado);
            }
        }

        [Fact]
        public async Task Metricas_semanais_contam_apenas_cancelamentos_explicitos_e_ignoram_expiracoes()
        {
            // Usa um horário ainda nesta semana local (daqui a 2h, garantidamente na semana corrente se não passar de sábado 22h;
            // para ser determinístico em qualquer dia da semana, escolhe um horário dentro da semana local atual).
            var fuso = AgendaPadrao.ObterFusoHorario();
            var agoraUtc = DateTime.UtcNow;
            var hojeLocal = TimeZoneInfo.ConvertTimeFromUtc(agoraUtc, fuso).Date;
            int diff = (7 + (hojeLocal.DayOfWeek - DayOfWeek.Sunday)) % 7;
            var sabado18hLocal = hojeLocal.AddDays(6 - diff).AddHours(18);
            var horarioNaSemana = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(sabado18hLocal, DateTimeKind.Unspecified), fuso);
            if (horarioNaSemana <= agoraUtc.AddMinutes(10))
                horarioNaSemana = agoraUtc.AddMinutes(10);

            // 1. Consulta confirmada (ativa)
            await InserirAsync(_banco, NovaConsulta(_psicologoId, horarioNaSemana), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            // 2. Reserva expirada sem pagamento (NÃO deve contar em Canceladas)
            await InserirExpiradaAsync(_banco, _psicologoId, horarioNaSemana.AddHours(1));

            // 3. Cancelamento explícito pelo admin (DEVE contar em Canceladas)
            var cancelada = await InserirAsync(_banco, NovaConsulta(_psicologoId, horarioNaSemana.AddHours(2)), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });
            await using (var context = _banco.CriarContexto())
                await CriarCancelarUseCase(context).ExecutarAsync(cancelada.Id, "psicologa@teste.local", "Teste", porAdmin: true);

            await using (var context = _banco.CriarContexto())
            {
                var metricas = await new ObterMetricasSemanaisUseCase(new ConsultaRepository(context), AgendaPadrao)
                    .ExecutarAsync(_psicologoId);

                Assert.Equal(1, metricas.Agendadas);
                Assert.Equal(1, metricas.Canceladas);
            }
        }

        private sealed class FakeCalendarService : ICalendarService
        {
            public List<Guid> Removidas { get; } = [];
            public Task CriarEventoAsync(Consulta consulta) => Task.CompletedTask;
            public Task AtualizarEventoAsync(Consulta consulta) => Task.CompletedTask;
            public Task RemoverEventoAsync(Consulta consulta)
            {
                Removidas.Add(consulta.Id);
                return Task.CompletedTask;
            }
        }

        private sealed class FakeEmailService : IEmailService
        {
            public List<Guid> CancelamentosEnviados { get; } = [];
            public Task EnviarEmailConfirmacaoAsync(Consulta consulta) => Task.CompletedTask;
            public Task EnviarEmailReagendamentoAsync(Consulta consulta) => Task.CompletedTask;
            public Task EnviarEmailPagamentoSemHorarioAsync(Consulta consulta) => Task.CompletedTask;
            public Task EnviarEmailCancelamentoAsync(Consulta consulta, bool estavaPaga)
            {
                if (estavaPaga) CancelamentosEnviados.Add(consulta.Id);
                return Task.CompletedTask;
            }
            public Task EnviarAvisoPsicologoAsync(string destinatario, string assunto, string corpo) => Task.CompletedTask;
        }
    }
}
