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
    public class ReagendarConsultaTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();
        private static readonly AgendaOptions AgendaPadrao = new() { TimeZone = "America/Sao_Paulo" };

        public ReagendarConsultaTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        private sealed class FakeAgendaReagendamento : IAgendaPsicologoService
        {
            private readonly IReadOnlyList<DateTime> _horarios;
            public (DateTime Inicio, DateTime Fim)? UltimoIntervaloIgnorado { get; private set; }

            public FakeAgendaReagendamento(params DateTime[] horarios) => _horarios = horarios;

            public Task<IEnumerable<DateTime>> ObterHorariosDisponiveisAsync(
                Guid psicologoId,
                DateTime inicio,
                DateTime fim,
                int duracaoMinutos,
                (DateTime Inicio, DateTime Fim)? intervaloIgnorar = null)
            {
                UltimoIntervaloIgnorado = intervaloIgnorar;
                return Task.FromResult<IEnumerable<DateTime>>(_horarios);
            }

            public Task<IReadOnlyList<EventoAgenda>> ObterEventosAsync(DateTime inicioUtc, DateTime fimUtc) =>
                Task.FromResult<IReadOnlyList<EventoAgenda>>(Array.Empty<EventoAgenda>());
        }

        private sealed class FakeCalendarService : ICalendarService
        {
            public List<Guid> Atualizadas { get; } = [];
            public Task CriarEventoAsync(Consulta consulta) => Task.CompletedTask;
            public Task AtualizarEventoAsync(Consulta consulta)
            {
                Atualizadas.Add(consulta.Id);
                return Task.CompletedTask;
            }
            public Task RemoverEventoAsync(Consulta consulta) => Task.CompletedTask;
        }

        private sealed class FakeEmailService : IEmailService
        {
            public List<Guid> ReagendamentosPaciente { get; } = [];
            public List<string> AvisosPsicologo { get; } = [];

            public Task EnviarEmailConfirmacaoAsync(Consulta consulta) => Task.CompletedTask;
            public Task EnviarEmailReagendamentoAsync(Consulta consulta)
            {
                ReagendamentosPaciente.Add(consulta.Id);
                return Task.CompletedTask;
            }
            public Task EnviarEmailPagamentoSemHorarioAsync(Consulta consulta) => Task.CompletedTask;
            public Task EnviarEmailCancelamentoAsync(Consulta consulta, bool estavaPaga) => Task.CompletedTask;
            public Task EnviarAvisoPsicologoAsync(string destinatario, string assunto, string corpo)
            {
                AvisosPsicologo.Add($"{destinatario}|{assunto}");
                return Task.CompletedTask;
            }
        }

        private static ReagendarConsultaUseCase CriarReagendarUseCase(ApplicationDbContext context, IAgendaPsicologoService agenda)
        {
            var consultaRepo = new ConsultaRepository(context);
            return new ReagendarConsultaUseCase(
                consultaRepo,
                agenda,
                new ObterHorariosDisponiveisUseCase(agenda, consultaRepo),
                new TarefaRepository(context),
                new UnitOfWork(context));
        }

        [Fact]
        public async Task Paciente_reagenda_consulta_confirmada_enfileira_patch_e_emails_e_processa_fila()
        {
            var agendaOpcoes = new AgendaOptions { PsicologoId = _psicologoId, TimeZone = "America/Sao_Paulo" };
            await using (var context = _banco.CriarContexto())
            {
                context.Psicologos.Add(new Psicologo(_psicologoId, "psicologa@teste.local", "agenda@teste.local"));
                await context.SaveChangesAsync();
            }

            var original = Amanha(10).AddDays(1);
            var novoHorario = Amanha(15).AddDays(3);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, original), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            var agendaFake = new FakeAgendaReagendamento(novoHorario);
            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarReagendarUseCase(context, agendaFake).ExecutarAsync(
                    consulta.Id, novoHorario, "paciente@teste.local", porAdmin: false, pacienteIdEsperado: consulta.PacienteId);

                Assert.True(res.Encontrada);
                Assert.Equal(original, res.DataHoraAnterior);
                Assert.Equal(novoHorario, res.NovaDataHora);
                Assert.Equal(1, res.QuantidadeReagendamentos);
                Assert.False(res.CancelamentoOnlineBloqueado);
            }

            Assert.Equal((original, original.AddMinutes(50)), agendaFake.UltimoIntervaloIgnorado);

            var recarregada = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(novoHorario, recarregada.DataHora);
            Assert.Equal(novoHorario.AddMinutes(50), recarregada.DataFim);
            Assert.Equal(original, recarregada.DataHoraAnterior);
            Assert.Equal(1, recarregada.QuantidadeReagendamentos);

            var calendarFake = new FakeCalendarService();
            var emailFake = new FakeEmailService();

            await using (var context = _banco.CriarContexto())
            {
                var psicologoAtual = new PsicologoAtual(new PsicologoRepository(context), agendaOpcoes);
                var processador = new ProcessarTarefasUseCase(
                    new TarefaRepository(context),
                    new PendenciaRepository(context),
                    new ConsultaRepository(context),
                    calendarFake,
                    emailFake,
                    psicologoAtual,
                    new UnitOfWork(context),
                    agendaOpcoes);

                var totalProcessadas = 0;
                int lote;
                while ((lote = await processador.ExecutarAsync()) > 0)
                    totalProcessadas += lote;
                Assert.True(totalProcessadas >= 3);
            }

            Assert.Contains(consulta.Id, calendarFake.Atualizadas);
            Assert.Contains(consulta.Id, emailFake.ReagendamentosPaciente);
            Assert.Contains(emailFake.AvisosPsicologo, a => a.Contains("psicologa@teste.local") && a.Contains("reagendada"));

            var tarefas = await TarefasAsync(_banco, consulta.Id);
            Assert.All(tarefas, t => Assert.NotNull(t.ConcluidaEm));
        }

        [Fact]
        public async Task Reagendar_para_horario_que_sobrepoe_o_proprio_horario_anterior_funciona()
        {
            var original = Amanha(10); // 10:00 - 10:50
            var sobreposto = original.AddMinutes(30); // 10:30 - 11:20 (sobrepõe 20 min do horário antigo)
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, original, duracaoMinutos: 50), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            var agendaFake = new FakeAgendaReagendamento(sobreposto);
            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarReagendarUseCase(context, agendaFake).ExecutarAsync(
                    consulta.Id, sobreposto, "paciente@teste.local", porAdmin: false, pacienteIdEsperado: consulta.PacienteId);

                Assert.True(res.Encontrada);
                Assert.Equal(sobreposto, res.NovaDataHora);
            }

            var recarregada = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(sobreposto, recarregada.DataHora);
            Assert.Equal(sobreposto.AddMinutes(50), recarregada.DataFim);
        }

        [Fact]
        public async Task Reagendar_para_horario_ocupado_por_outra_consulta_lanca_horario_indisponivel()
        {
            var horarioConsulta1 = Amanha(10);
            var horarioConsulta2 = Amanha(14);

            var consulta1 = await InserirAsync(_banco, NovaConsulta(_psicologoId, horarioConsulta1), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });
            await InserirAsync(_banco, NovaConsulta(_psicologoId, horarioConsulta2), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            var agendaFake = new FakeAgendaReagendamento(horarioConsulta2);
            await using (var context = _banco.CriarContexto())
            {
                await Assert.ThrowsAsync<HorarioIndisponivelException>(() =>
                    CriarReagendarUseCase(context, agendaFake).ExecutarAsync(
                        consulta1.Id, horarioConsulta2, "paciente@teste.local", porAdmin: false, pacienteIdEsperado: consulta1.PacienteId));
            }

            Assert.Equal(horarioConsulta1, (await RecarregarAsync(_banco, consulta1.Id)).DataHora);
        }

        [Fact]
        public async Task Paciente_nao_pode_reagendar_consulta_de_outro_paciente_anti_idor()
        {
            var original = Amanha(10);
            var novoHorario = Amanha(16);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, original), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            var agendaFake = new FakeAgendaReagendamento(novoHorario);
            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarReagendarUseCase(context, agendaFake).ExecutarAsync(
                    consulta.Id, novoHorario, "invasor@teste.local", porAdmin: false, pacienteIdEsperado: Guid.NewGuid());

                Assert.False(res.Encontrada);
            }

            Assert.Equal(original, (await RecarregarAsync(_banco, consulta.Id)).DataHora);
        }

        [Fact]
        public async Task Brecha_2h_para_12h_persiste_no_postgres_e_bloqueia_cancelamento_online()
        {
            var original = DateTime.UtcNow.AddHours(3);
            var novoHorario = DateTime.UtcNow.AddDays(7);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, original), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            var agendaFake = new FakeAgendaReagendamento(novoHorario);
            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarReagendarUseCase(context, agendaFake).ExecutarAsync(
                    consulta.Id, novoHorario, "paciente@teste.local", porAdmin: false, pacienteIdEsperado: consulta.PacienteId);

                Assert.True(res.Encontrada);
                Assert.True(res.CancelamentoOnlineBloqueado);
            }

            // Tenta cancelar na sequência: deve ser bloqueado mesmo faltando 7 dias
            await using (var context = _banco.CriarContexto())
            {
                var cancelar = new CancelarConsultaUseCase(
                    new ConsultaRepository(context),
                    new TarefaRepository(context),
                    new PendenciaRepository(context),
                    new UnitOfWork(context),
                    AgendaPadrao);

                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    cancelar.ExecutarAsync(consulta.Id, "paciente@teste.local", null, porAdmin: false, pacienteIdEsperado: consulta.PacienteId));
            }

            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, consulta.Id)).Status);
        }

        [Fact]
        public async Task Admin_reagenda_sem_limite_e_nao_enfileira_aviso_para_si_mesmo()
        {
            var original = DateTime.UtcNow.AddMinutes(40);
            var novoHorario = Amanha(11);
            var consulta = await InserirAsync(_banco, NovaConsulta(_psicologoId, original), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            var agendaFake = new FakeAgendaReagendamento(novoHorario);
            await using (var context = _banco.CriarContexto())
            {
                var res = await CriarReagendarUseCase(context, agendaFake).ExecutarAsync(
                    consulta.Id, novoHorario, "psicologa@teste.local", porAdmin: true);

                Assert.True(res.Encontrada);
                Assert.False(res.CancelamentoOnlineBloqueado);
            }

            var tarefas = await TarefasAsync(_banco, consulta.Id);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.AtualizarEventoAgenda);
            Assert.Contains(tarefas, t => t.Tipo == TipoTarefa.EnviarEmailReagendamento);
            Assert.DoesNotContain(tarefas, t => t.Tipo == TipoTarefa.AvisarPsicologoReagendamento);
        }
    }
}
