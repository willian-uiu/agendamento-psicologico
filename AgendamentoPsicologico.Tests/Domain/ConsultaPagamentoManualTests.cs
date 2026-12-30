using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Tests.Domain
{
    public class ConsultaPagamentoManualTests
    {
        private static Consulta CriarConsultaFutura(int horasNoFuturo = 48) =>
            new(
                Guid.NewGuid(),
                "Paciente Teste",
                "paciente@teste.local",
                Guid.NewGuid(),
                DateTime.UtcNow.AddHours(horasNoFuturo),
                150m,
                50);

        [Fact]
        public void ConfirmarPagamentoManual_em_pendente_grava_forma_data_e_auditoria()
        {
            var consulta = CriarConsultaFutura();
            var agora = DateTime.UtcNow;
            var pagoOntem = agora.AddDays(-1);

            consulta.ConfirmarPagamentoManual(
                FormaPagamento.PixManual,
                pagoOntem,
                "psicologa@consultorio.local",
                "Comprovante enviado no WhatsApp",
                agora);

            Assert.Equal(StatusConsulta.Confirmada, consulta.Status);
            Assert.Equal(FormaPagamento.PixManual, consulta.FormaPagamento);
            Assert.Null(consulta.Parcelas);
            Assert.Equal(pagoOntem, consulta.PagoEm);
            Assert.Equal("psicologa@consultorio.local", consulta.PagamentoAlteradoManualmentePor);
            Assert.Equal(agora, consulta.PagamentoAlteradoManualmenteEm);
            Assert.Equal("Comprovante enviado no WhatsApp", consulta.ObservacaoPagamento);
        }

        [Fact]
        public void ConfirmarPagamentoManual_rejeita_forma_nao_informada_e_data_futura()
        {
            var consulta = CriarConsultaFutura();
            var agora = DateTime.UtcNow;

            Assert.Throws<DomainValidationException>(() =>
                consulta.ConfirmarPagamentoManual(FormaPagamento.NaoInformada, agora, "admin@teste.local", null, agora));

            Assert.Throws<DomainValidationException>(() =>
                consulta.ConfirmarPagamentoManual(FormaPagamento.DinheiroTransferencia, agora.AddHours(1), "admin@teste.local", null, agora));
        }

        [Fact]
        public void ConfirmarPagamentoManual_rejeita_consulta_ja_confirmada()
        {
            var consulta = CriarConsultaFutura();
            consulta.RegistrarPagamento(FormaPagamento.Pix);
            consulta.ConfirmarAgendamento();

            Assert.Throws<DomainValidationException>(() =>
                consulta.ConfirmarPagamentoManual(FormaPagamento.PixManual, DateTime.UtcNow, "admin@teste.local", null, DateTime.UtcNow));
        }

        [Fact]
        public void ReverterPagamentoParaPendente_limpa_pagoEm_renova_expiraEm_e_exige_motivo()
        {
            var consulta = CriarConsultaFutura(48);
            consulta.RegistrarPagamento(FormaPagamento.CartaoCredito, 3);
            consulta.ConfirmarAgendamento();

            var agora = DateTime.UtcNow;

            Assert.Throws<DomainValidationException>(() =>
                consulta.ReverterPagamentoParaPendente("admin@teste.local", "   ", agora));

            consulta.ReverterPagamentoParaPendente("admin@teste.local", "Confirmação lançada na consulta errada", agora);

            Assert.Equal(StatusConsulta.Pendente, consulta.Status);
            Assert.Null(consulta.PagoEm);
            Assert.Equal(FormaPagamento.NaoInformada, consulta.FormaPagamento);
            Assert.Null(consulta.Parcelas);
            Assert.True(consulta.ExpiraEm >= agora.AddHours(23).AddMinutes(59));
            Assert.Equal("admin@teste.local", consulta.PagamentoAlteradoManualmentePor);
            Assert.Equal("Confirmação lançada na consulta errada", consulta.ObservacaoPagamento);
        }

        [Fact]
        public void ReverterPagamentoParaPendente_rejeita_consulta_que_ja_ocorreu()
        {
            var consulta = CriarConsultaFutura(2);
            consulta.RegistrarPagamento(FormaPagamento.Pix);
            consulta.ConfirmarAgendamento();

            var depoisDaSessao = consulta.DataHora.AddHours(1);
            Assert.Throws<DomainValidationException>(() =>
                consulta.ReverterPagamentoParaPendente("admin@teste.local", "Estorno", depoisDaSessao));
        }

        [Fact]
        public void EstornarConsultaPassada_cancela_limpa_pagoEm_e_rejeita_consulta_futura()
        {
            var consulta = CriarConsultaFutura(2);
            consulta.RegistrarPagamento(FormaPagamento.CartaoCredito, 2);
            consulta.ConfirmarAgendamento();

            // Não permite estornar como passada enquanto ainda está no futuro
            Assert.Throws<DomainValidationException>(() =>
                consulta.EstornarConsultaPassada("admin@teste.local", "Estorno manual", DateTime.UtcNow));

            var depoisDaSessao = consulta.DataHora.AddHours(3);
            Assert.Throws<DomainValidationException>(() =>
                consulta.EstornarConsultaPassada("admin@teste.local", "", depoisDaSessao));

            consulta.EstornarConsultaPassada("admin@teste.local", "Estorno acordado após falha técnica", depoisDaSessao);

            Assert.Equal(StatusConsulta.Cancelada, consulta.Status);
            Assert.Null(consulta.PagoEm);
            Assert.Equal(FormaPagamento.NaoInformada, consulta.FormaPagamento);
            Assert.Null(consulta.Parcelas);
            Assert.Equal("admin@teste.local", consulta.CanceladaPor);
            Assert.Equal("Estorno acordado após falha técnica", consulta.MotivoCancelamento);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(13)]
        public void RegistrarPagamento_cartao_rejeita_parcelas_fora_do_limite(int parcelas)
        {
            var consulta = CriarConsultaFutura();
            Assert.Throws<DomainValidationException>(() =>
                consulta.RegistrarPagamento(FormaPagamento.CartaoCredito, parcelas));
        }

        [Fact]
        public void RegistrarPagamento_cartao_valido_armazena_forma_e_parcelas()
        {
            var consulta = CriarConsultaFutura();
            consulta.RegistrarPagamento(FormaPagamento.CartaoCredito, 6);

            Assert.Equal(StatusConsulta.Paga, consulta.Status);
            Assert.Equal(FormaPagamento.CartaoCredito, consulta.FormaPagamento);
            Assert.Equal(6, consulta.Parcelas);
            Assert.NotNull(consulta.PagoEm);
        }
    }
}
