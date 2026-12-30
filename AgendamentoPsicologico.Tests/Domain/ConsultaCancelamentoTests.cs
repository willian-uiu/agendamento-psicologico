using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Tests.Domain
{
    public class ConsultaCancelamentoTests
    {
        private static Consulta CriarConsultaConfirmada(DateTime dataHoraUtc)
        {
            var consulta = new Consulta(
                Guid.NewGuid(),
                "Paciente Teste",
                "paciente@teste.local",
                Guid.NewGuid(),
                dataHoraUtc,
                150m,
                50);
            consulta.RegistrarPagamento();
            consulta.ConfirmarAgendamento();
            return consulta;
        }

        [Fact]
        public void Antecedencia_minima_de_cancelamento_do_paciente_e_12_horas()
        {
            Assert.Equal(TimeSpan.FromHours(12), Consulta.AntecedenciaMinimaCancelamentoPaciente);
        }

        [Fact]
        public void Paciente_pode_cancelar_consulta_confirmada_com_exatamente_12h_de_antecedencia()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddHours(12));

            Assert.True(consulta.PodeSerCanceladaPeloPaciente(agora));

            var estavaPaga = consulta.Cancelar("paciente@teste.local", "Imprevisto", porAdmin: false, agora);

            Assert.True(estavaPaga);
            Assert.Equal(StatusConsulta.Cancelada, consulta.Status);
            Assert.Equal("paciente@teste.local", consulta.CanceladaPor);
            Assert.Equal("Imprevisto", consulta.MotivoCancelamento);
        }

        [Fact]
        public void Paciente_nao_pode_cancelar_consulta_confirmada_com_menos_de_12h()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddHours(11).AddMinutes(59));

            Assert.False(consulta.PodeSerCanceladaPeloPaciente(agora));

            var ex = Assert.Throws<DomainValidationException>(() =>
                consulta.Cancelar("paciente@teste.local", null, porAdmin: false, agora));

            Assert.Contains("12 horas", ex.Message);
            Assert.Equal(StatusConsulta.Confirmada, consulta.Status);
        }

        [Fact]
        public void Paciente_pode_cancelar_reserva_pendente_mesmo_com_menos_de_12h()
        {
            var agora = DateTime.UtcNow;
            var consulta = new Consulta(
                Guid.NewGuid(),
                "Paciente Teste",
                "paciente@teste.local",
                Guid.NewGuid(),
                agora.AddHours(2),
                150m,
                50);

            Assert.True(consulta.PodeSerCanceladaPeloPaciente(agora));

            var estavaPaga = consulta.Cancelar("paciente@teste.local", null, porAdmin: false, agora);

            Assert.False(estavaPaga);
            Assert.Equal(StatusConsulta.Cancelada, consulta.Status);
        }

        [Fact]
        public void Admin_pode_cancelar_consulta_confirmada_mesmo_com_menos_de_12h()
        {
            var agora = DateTime.UtcNow;
            var consulta = CriarConsultaConfirmada(agora.AddHours(1));

            var estavaPaga = consulta.Cancelar("psicologa@teste.local", "Emergência", porAdmin: true, agora);

            Assert.True(estavaPaga);
            Assert.Equal(StatusConsulta.Cancelada, consulta.Status);
        }
    }
}
