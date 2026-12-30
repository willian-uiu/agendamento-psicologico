using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices;
using Google.Apis.Calendar.v3.Data;

namespace AgendamentoPsicologico.Tests.Domain
{
    public class ConsultaReagendamentoTests
    {
        private static Consulta CriarConsultaConfirmada(DateTime dataHoraUtc, int duracaoMinutos = 50, Guid? pacoteId = null, decimal desconto = 0m)
        {
            var consulta = new Consulta(
                Guid.NewGuid(),
                "Paciente Teste",
                "paciente@teste.local",
                Guid.NewGuid(),
                dataHoraUtc,
                150m,
                duracaoMinutos,
                pacoteId,
                desconto);
            consulta.RegistrarPagamento();
            consulta.ConfirmarAgendamento();
            return consulta;
        }

        [Fact]
        public void Antecedencia_minima_de_reagendamento_e_2h_e_limite_1x()
        {
            Assert.Equal(TimeSpan.FromHours(2), Consulta.AntecedenciaMinimaReagendamentoPaciente);
            Assert.Equal(1, Consulta.LimiteReagendamentosPaciente);
        }

        [Fact]
        public void Paciente_reagenda_consulta_confirmada_com_2h_e_preserva_valor_duracao_e_pacote()
        {
            var agora = DateTime.UtcNow;
            var pacoteId = Guid.NewGuid();
            var original = agora.AddHours(24);
            var novoHorario = agora.AddDays(5);
            var consulta = CriarConsultaConfirmada(original, duracaoMinutos: 60, pacoteId: pacoteId, desconto: 10m);

            Assert.True(consulta.PodeSerReagendadaPeloPaciente(agora));

            consulta.Reagendar(novoHorario, "paciente@teste.local", porAdmin: false, agora);

            Assert.Equal(novoHorario, consulta.DataHora);
            Assert.Equal(novoHorario.AddMinutes(60), consulta.DataFim);
            Assert.Equal(original, consulta.DataHoraAnterior);
            Assert.Equal(agora, consulta.ReagendadaEm);
            Assert.Equal("paciente@teste.local", consulta.ReagendadaPor);
            Assert.Equal(1, consulta.QuantidadeReagendamentos);
            Assert.Equal(150m, consulta.Valor);
            Assert.Equal(60, consulta.DuracaoMinutos);
            Assert.Equal(pacoteId, consulta.PacoteId);
            Assert.Equal(10m, consulta.DescontoPercentual);
            Assert.False(consulta.CancelamentoOnlineBloqueado);
            Assert.True(consulta.PodeSerCanceladaPeloPaciente(agora));
            Assert.False(consulta.PodeSerReagendadaPeloPaciente(agora)); // Limite de 1x atingido
        }

        [Fact]
        public void Paciente_nao_pode_reagendar_com_menos_de_2h()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddHours(1).AddMinutes(59));

            Assert.False(consulta.PodeSerReagendadaPeloPaciente(agora));

            var ex = Assert.Throws<DomainValidationException>(() =>
                consulta.Reagendar(agora.AddDays(2), "paciente@teste.local", porAdmin: false, agora));

            Assert.Contains("2 horas", ex.Message);
            Assert.Equal(0, consulta.QuantidadeReagendamentos);
        }

        [Fact]
        public void Paciente_nao_pode_reagendar_para_novo_horario_com_menos_de_2h()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddDays(2));

            var ex = Assert.Throws<DomainValidationException>(() =>
                consulta.Reagendar(agora.AddMinutes(45), "paciente@teste.local", porAdmin: false, agora));

            Assert.Contains("2 horas", ex.Message);
        }

        [Fact]
        public void Paciente_nao_pode_reagendar_segunda_vez()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddDays(2));
            consulta.Reagendar(agora.AddDays(4), "paciente@teste.local", porAdmin: false, agora);

            var ex = Assert.Throws<DomainValidationException>(() =>
                consulta.Reagendar(agora.AddDays(6), "paciente@teste.local", porAdmin: false, agora));

            Assert.Contains("já foi reagendada", ex.Message);
            Assert.Equal(1, consulta.QuantidadeReagendamentos);
        }

        [Fact]
        public void Brecha_2h_para_12h_reagendar_com_menos_de_12h_bloqueia_cancelamento_online_na_nova_data()
        {
            var agora = DateTime.UtcNow;
            // Faltam 3h: não pode cancelar (< 12h), mas pode reagendar (>= 2h)
            var consulta = CriarConsultaConfirmada(agora.AddHours(3));
            Assert.False(consulta.PodeSerCanceladaPeloPaciente(agora));
            Assert.True(consulta.PodeSerReagendadaPeloPaciente(agora));

            // Paciente move para daqui a 10 dias
            consulta.Reagendar(agora.AddDays(10), "paciente@teste.local", porAdmin: false, agora);

            // Mesmo faltando 10 dias, o cancelamento online continua bloqueado
            Assert.True(consulta.CancelamentoOnlineBloqueado);
            Assert.False(consulta.PodeSerCanceladaPeloPaciente(agora));
            var ex = Assert.Throws<DomainValidationException>(() =>
                consulta.Cancelar("paciente@teste.local", null, porAdmin: false, agora));
            Assert.Contains("menos de 12 horas", ex.Message);

            // Admin continua podendo cancelar normalmente
            var estavaPaga = consulta.Cancelar("psicologa@teste.local", "Acordo direto", porAdmin: true, agora);
            Assert.True(estavaPaga);
            Assert.Equal(StatusConsulta.Cancelada, consulta.Status);
        }

        [Fact]
        public void Admin_reagendar_com_menos_de_12h_nao_bloqueia_cancelamento_online_do_paciente()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddHours(3));

            consulta.Reagendar(agora.AddDays(5), "psicologa@teste.local", porAdmin: true, agora);

            Assert.False(consulta.CancelamentoOnlineBloqueado);
            Assert.True(consulta.PodeSerCanceladaPeloPaciente(agora));

            // Admin pode reagendar novamente sem limite de quantidade ou antecedência
            consulta.Reagendar(agora.AddHours(1), "psicologa@teste.local", porAdmin: true, agora);
            Assert.Equal(2, consulta.QuantidadeReagendamentos);
        }

        [Fact]
        public void SubtrairIntervalo_divide_bloco_fundido_do_google_freebusy_corretamente()
        {
            var baseUtc = new DateTime(2026, 12, 28, 9, 0, 0, DateTimeKind.Utc);
            // Bloco fundido 09:00-12:00 contendo o evento antigo da consulta em 10:00-10:50
            var bloqueios = new List<TimePeriod>
            {
                new()
                {
                    StartDateTimeOffset = new DateTimeOffset(baseUtc),
                    EndDateTimeOffset = new DateTimeOffset(baseUtc.AddHours(3))
                }
            };

            var resultado = GoogleCalendarService.SubtrairIntervalo(bloqueios, baseUtc.AddHours(1), baseUtc.AddHours(1).AddMinutes(50));

            Assert.Equal(2, resultado.Count);
            Assert.Equal(new DateTimeOffset(baseUtc), resultado[0].StartDateTimeOffset);
            Assert.Equal(new DateTimeOffset(baseUtc.AddHours(1)), resultado[0].EndDateTimeOffset);
            Assert.Equal(new DateTimeOffset(baseUtc.AddHours(1).AddMinutes(50)), resultado[1].StartDateTimeOffset);
            Assert.Equal(new DateTimeOffset(baseUtc.AddHours(3)), resultado[1].EndDateTimeOffset);
        }
    }
}
