using System;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Domain.Entities
{
    public class Consulta
    {
        public Guid Id { get; private set; }
        public Guid PacienteId { get; private set; }
        public string EmailPaciente { get; private set; }
        public string NomePaciente { get; private set; }
        public Guid PsicologoId { get; private set; }
        public DateTime DataHora { get; private set; }
        public StatusConsulta Status { get; private set; }
        public DateTime ExpiraEm { get; private set; }

        // Congelados no agendamento: mudar o preço/duração do paciente não altera consultas já criadas
        public decimal Valor { get; private set; }
        public int DuracaoMinutos { get; private set; }
        public DateTime DataFim { get; private set; }

        // Agrupamento de consultas agendadas em pacote (1 único Pix) e percentual de desconto aplicado
        public Guid? PacoteId { get; private set; }
        public decimal DescontoPercentual { get; private set; }

        // Auditoria de pagamento (regime de caixa para Receita Saúde), cancelamento e reagendamento
        public DateTime? PagoEm { get; private set; }
        public FormaPagamento FormaPagamento { get; private set; }
        public int? Parcelas { get; private set; }
        public DateTime? PagamentoAlteradoManualmenteEm { get; private set; }
        public string? PagamentoAlteradoManualmentePor { get; private set; }
        public string? ObservacaoPagamento { get; private set; }
        public DateTime? CanceladaEm { get; private set; }
        public string? CanceladaPor { get; private set; }
        public string? MotivoCancelamento { get; private set; }
        public int QuantidadeReagendamentos { get; private set; }
        public DateTime? ReagendadaEm { get; private set; }
        public string? ReagendadaPor { get; private set; }
        public DateTime? DataHoraAnterior { get; private set; }
        // Sticky true apenas quando o PACIENTE reagenda faltando < 12h para o horário original (não penaliza reagendamento pelo admin)
        public bool CancelamentoOnlineBloqueado { get; private set; }

        // Mesmo prazo do date_of_expiration do Pix: pendente não paga libera o horário
        public static readonly TimeSpan PrazoPagamento = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan PrazoPagamentoAposReversao = TimeSpan.FromHours(24);
        public static readonly TimeSpan AntecedenciaMinimaCancelamentoPaciente = TimeSpan.FromHours(12);
        public static readonly TimeSpan AntecedenciaMinimaReagendamentoPaciente = TimeSpan.FromHours(2);
        public const int LimiteReagendamentosPaciente = 1;
        public const int MotivoTamanhoMaximo = 500;
        public const int ParcelasMinimo = 1;
        public const int ParcelasMaximo = 12;

        // EF Core: sem este construtor o EF usaria o público e a validação de data futura
        // quebraria a leitura de consultas passadas
        protected Consulta() { }

        // O construtor garante que a entidade sempre nasça em um estado válido
        public Consulta(
            Guid pacienteId,
            string nomePaciente,
            string emailPaciente,
            Guid psicologoId,
            DateTime dataHora,
            decimal valor,
            int duracaoMinutos,
            Guid? pacoteId = null,
            decimal descontoPercentual = 0m,
            DateTime? expiraEm = null)
        {
            if (dataHora <= DateTime.UtcNow)
                throw new DomainValidationException("A data e hora da consulta devem estar no futuro.");
            if (valor <= 0)
                throw new DomainValidationException("O valor da consulta deve ser maior que zero.");
            if (duracaoMinutos <= 0)
                throw new DomainValidationException("A duração da consulta deve ser maior que zero.");
            if (descontoPercentual < 0m || descontoPercentual > 100m)
                throw new DomainValidationException("O percentual de desconto deve estar entre 0% e 100%.");

            Valor = valor;
            DuracaoMinutos = duracaoMinutos;
            DataFim = dataHora.AddMinutes(duracaoMinutos);
            PacoteId = pacoteId;
            DescontoPercentual = descontoPercentual;

            Id = Guid.NewGuid();
            PacienteId = pacienteId;
            NomePaciente = nomePaciente ?? "Paciente não identificado";
            EmailPaciente = emailPaciente ?? string.Empty;
            PsicologoId = psicologoId;
            DataHora = dataHora;
            
            // A consulta sempre nasce como Pendente
            Status = StatusConsulta.Pendente;
            ExpiraEm = expiraEm ?? DateTime.UtcNow.Add(PrazoPagamento);
        }

        public bool PendenteVencida(DateTime agoraUtc) =>
            Status == StatusConsulta.Pendente && ExpiraEm <= agoraUtc;

        public void Expirar()
        {
            if (Status != StatusConsulta.Pendente)
                throw new DomainValidationException("Apenas consultas pendentes podem expirar.");

            Status = StatusConsulta.Cancelada;
        }

        // Status que ocupam horário na agenda (os demais liberam o slot)
        public bool OcupaHorario(DateTime agoraUtc) =>
            Status is StatusConsulta.Paga or StatusConsulta.Confirmada
            || (Status == StatusConsulta.Pendente && !PendenteVencida(agoraUtc));

        // Pagamento chegou depois de a consulta expirar, com o horário ainda livre: a consulta volta a valer
        public void ReativarAposPagamentoTardio(FormaPagamento formaPagamento = FormaPagamento.Pix, int? parcelas = null)
        {
            if (Status != StatusConsulta.Cancelada)
                throw new DomainValidationException("Apenas consultas canceladas podem ser reativadas por pagamento.");

            PagoEm ??= DateTime.UtcNow;
            DefinirDetalhesPagamento(formaPagamento, parcelas);
            Status = StatusConsulta.Confirmada;
        }

        // Pagamento chegou depois de a consulta expirar, mas o horário já foi ocupado por outro paciente
        public void MarcarAguardandoRemarcacao(FormaPagamento formaPagamento = FormaPagamento.Pix, int? parcelas = null)
        {
            if (Status != StatusConsulta.Cancelada)
                throw new DomainValidationException("Apenas consultas canceladas podem aguardar remarcação.");

            PagoEm ??= DateTime.UtcNow;
            DefinirDetalhesPagamento(formaPagamento, parcelas);
            Status = StatusConsulta.AguardandoRemarcacao;
        }

        public void Remarcar(DateTime novaDataHora)
        {
            if (Status != StatusConsulta.AguardandoRemarcacao)
                throw new DomainValidationException("Apenas consultas aguardando remarcação podem ser remarcadas por aqui.");
            if (novaDataHora <= DateTime.UtcNow)
                throw new DomainValidationException("O novo horário deve estar no futuro.");

            DataHora = novaDataHora;
            DataFim = novaDataHora.AddMinutes(DuracaoMinutos);
            Status = StatusConsulta.Confirmada;
        }

        public void ValidarReagendamento(DateTime novaDataHoraUtc, string reagendadaPor, bool porAdmin, DateTime agoraUtc)
        {
            if (string.IsNullOrWhiteSpace(reagendadaPor))
                throw new DomainValidationException("Identificação de quem reagenda é obrigatória.");
            if (Status is not (StatusConsulta.Confirmada or StatusConsulta.Paga))
                throw new DomainValidationException("Apenas consultas confirmadas ou pagas podem ser reagendadas.");
            if (DataHora <= agoraUtc)
                throw new DomainValidationException("Não é possível reagendar uma consulta que já ocorreu.");
            if (novaDataHoraUtc == DataHora)
                throw new DomainValidationException("Escolha um horário diferente do atual.");

            if (!porAdmin)
            {
                if (QuantidadeReagendamentos >= LimiteReagendamentosPaciente)
                    throw new DomainValidationException("Esta consulta já foi reagendada uma vez. Para nova alteração, entre em contato com o consultório.");
                if ((DataHora - agoraUtc) < AntecedenciaMinimaReagendamentoPaciente)
                    throw new DomainValidationException("O reagendamento online pelo paciente deve ser feito com pelo menos 2 horas de antecedência. Entre em contato com o consultório.");
                if ((novaDataHoraUtc - agoraUtc) < AntecedenciaMinimaReagendamentoPaciente)
                    throw new DomainValidationException("O novo horário deve ter pelo menos 2 horas de antecedência.");
            }
            else if (novaDataHoraUtc <= agoraUtc)
            {
                throw new DomainValidationException("O novo horário deve estar no futuro.");
            }
        }

        public void Reagendar(DateTime novaDataHoraUtc, string reagendadaPor, bool porAdmin, DateTime agoraUtc)
        {
            ValidarReagendamento(novaDataHoraUtc, reagendadaPor, porAdmin, agoraUtc);

            // Fecha a brecha 2h -> 12h sem penalizar quando o reagendamento foi feito pelo psicólogo
            if (!porAdmin && (DataHora - agoraUtc) < AntecedenciaMinimaCancelamentoPaciente)
                CancelamentoOnlineBloqueado = true;

            DataHoraAnterior = DataHora;
            DataHora = novaDataHoraUtc;
            DataFim = novaDataHoraUtc.AddMinutes(DuracaoMinutos);
            ReagendadaEm = agoraUtc;
            ReagendadaPor = reagendadaPor.Trim();
            QuantidadeReagendamentos++;
        }

        public bool PodeSerReagendadaPeloPaciente(DateTime agoraUtc) =>
            Status is StatusConsulta.Confirmada or StatusConsulta.Paga
            && QuantidadeReagendamentos < LimiteReagendamentosPaciente
            && (DataHora - agoraUtc) >= AntecedenciaMinimaReagendamentoPaciente;

        public bool PodeSerReagendadaPeloAdmin(DateTime agoraUtc) =>
            Status is StatusConsulta.Confirmada or StatusConsulta.Paga
            && DataHora > agoraUtc;

        // True apenas para cancelamentos explícitos (exclui reservas pendentes que apenas expiraram sem pagamento)
        public bool EhCancelamentoExplicito =>
            Status == StatusConsulta.Cancelada && !string.IsNullOrWhiteSpace(CanceladaPor);

        // Cancela uma consulta futura. Retorna true se a consulta já estava paga (exige estorno/remoção do evento).
        public bool Cancelar(string canceladaPor, string? motivo, bool porAdmin, DateTime agoraUtc)
        {
            if (string.IsNullOrWhiteSpace(canceladaPor))
                throw new DomainValidationException("Identificação de quem cancela é obrigatória.");
            if (Status == StatusConsulta.Cancelada)
                throw new DomainValidationException("Esta consulta já está cancelada.");
            if (DataHora <= agoraUtc)
                throw new DomainValidationException("Não é possível cancelar uma consulta que já ocorreu.");

            var motivoLimpo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
            if (motivoLimpo?.Length > MotivoTamanhoMaximo)
                throw new DomainValidationException($"O motivo do cancelamento deve ter no máximo {MotivoTamanhoMaximo} caracteres.");

            var estavaPaga = Status is StatusConsulta.Paga or StatusConsulta.Confirmada or StatusConsulta.AguardandoRemarcacao;

            if (!porAdmin && estavaPaga && CancelamentoOnlineBloqueado)
                throw new DomainValidationException("Esta consulta foi reagendada com menos de 12 horas de antecedência do horário original e não pode ser cancelada online. Entre em contato com o consultório.");

            if (!porAdmin && estavaPaga && (DataHora - agoraUtc) < AntecedenciaMinimaCancelamentoPaciente)
                throw new DomainValidationException("O cancelamento online pelo paciente deve ser feito com pelo menos 12 horas de antecedência. Entre em contato com o consultório.");

            Status = StatusConsulta.Cancelada;
            CanceladaEm = agoraUtc;
            CanceladaPor = canceladaPor.Trim();
            MotivoCancelamento = motivoLimpo;
            return estavaPaga;
        }

        public bool PodeSerCanceladaPeloPaciente(DateTime agoraUtc)
        {
            if (Status == StatusConsulta.Cancelada || DataHora <= agoraUtc)
                return false;
            if (Status == StatusConsulta.Pendente)
                return true;
            if (CancelamentoOnlineBloqueado)
                return false;
            return (DataHora - agoraUtc) >= AntecedenciaMinimaCancelamentoPaciente;
        }

        // Consultas pagas exigem estorno, por isso só pendentes podem ser canceladas aqui
        public void CancelarPendente()
        {
            if (Status != StatusConsulta.Pendente)
                throw new DomainValidationException("Apenas consultas pendentes podem ser canceladas.");

            Status = StatusConsulta.Cancelada;
        }

        // O estado só muda através de métodos que expressam intenções do negócio
        public void RegistrarPagamento(FormaPagamento formaPagamento = FormaPagamento.Pix, int? parcelas = null)
        {
            if (Status != StatusConsulta.Pendente)
                throw new DomainValidationException("Apenas consultas pendentes podem receber pagamento.");

            PagoEm ??= DateTime.UtcNow;
            DefinirDetalhesPagamento(formaPagamento, parcelas);
            Status = StatusConsulta.Paga;
        }

        public void ConfirmarAgendamento()
        {
            // Lógica para mudar o status para 'Confirmada'
            if (Status != StatusConsulta.Paga)
                throw new DomainValidationException("A consulta precisa estar paga para ser confirmada no calendário.");

            Status = StatusConsulta.Confirmada;
        }

        public bool PodeConfirmarPagamentoManual() =>
            Status is StatusConsulta.Pendente or StatusConsulta.Cancelada;

        public bool PodeReverterPagamentoManual(DateTime agoraUtc) =>
            Status is StatusConsulta.Confirmada or StatusConsulta.Paga && DataHora > agoraUtc;

        public bool PodeEstornarConsultaPassada(DateTime agoraUtc) =>
            Status is StatusConsulta.Confirmada or StatusConsulta.Paga or StatusConsulta.AguardandoRemarcacao
            && DataHora <= agoraUtc;

        public void ConfirmarPagamentoManual(
            FormaPagamento formaPagamento,
            DateTime pagoEmUtc,
            string adminEmail,
            string? observacao,
            DateTime agoraUtc)
        {
            ValidarConfirmacaoManual(formaPagamento, pagoEmUtc, adminEmail, observacao, agoraUtc);

            PagoEm = DateTime.SpecifyKind(pagoEmUtc, DateTimeKind.Utc);
            DefinirDetalhesPagamento(formaPagamento, null);
            Status = StatusConsulta.Confirmada;
            CanceladaEm = null;
            CanceladaPor = null;
            MotivoCancelamento = null;
            PagamentoAlteradoManualmenteEm = agoraUtc;
            PagamentoAlteradoManualmentePor = adminEmail.Trim();
            ObservacaoPagamento = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        }

        public void MarcarAguardandoRemarcacaoManual(
            FormaPagamento formaPagamento,
            DateTime pagoEmUtc,
            string adminEmail,
            string? observacao,
            DateTime agoraUtc)
        {
            ValidarConfirmacaoManual(formaPagamento, pagoEmUtc, adminEmail, observacao, agoraUtc);

            PagoEm = DateTime.SpecifyKind(pagoEmUtc, DateTimeKind.Utc);
            DefinirDetalhesPagamento(formaPagamento, null);
            Status = StatusConsulta.AguardandoRemarcacao;
            CanceladaEm = null;
            CanceladaPor = null;
            MotivoCancelamento = null;
            PagamentoAlteradoManualmenteEm = agoraUtc;
            PagamentoAlteradoManualmentePor = adminEmail.Trim();
            ObservacaoPagamento = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        }

        public void ReverterPagamentoParaPendente(
            string adminEmail,
            string motivo,
            DateTime agoraUtc,
            TimeSpan? novoPrazo = null)
        {
            if (string.IsNullOrWhiteSpace(adminEmail))
                throw new DomainValidationException("Identificação do administrador é obrigatória.");
            if (string.IsNullOrWhiteSpace(motivo))
                throw new DomainValidationException("Informe o motivo para reverter o status de pagamento.");
            var motivoLimpo = motivo.Trim();
            if (motivoLimpo.Length > MotivoTamanhoMaximo)
                throw new DomainValidationException($"O motivo deve ter no máximo {MotivoTamanhoMaximo} caracteres.");
            if (Status is not (StatusConsulta.Confirmada or StatusConsulta.Paga))
                throw new DomainValidationException("Apenas consultas pagas ou confirmadas podem ser revertidas para pendente.");
            if (DataHora <= agoraUtc)
                throw new DomainValidationException("Consultas que já ocorreram não podem voltar para pendente. Use a opção de estorno/cancelamento.");

            var prazo = novoPrazo ?? PrazoPagamentoAposReversao;
            if (prazo <= TimeSpan.Zero)
                throw new DomainValidationException("O prazo de pagamento deve ser positivo.");

            Status = StatusConsulta.Pendente;
            PagoEm = null;
            FormaPagamento = FormaPagamento.NaoInformada;
            Parcelas = null;
            ExpiraEm = agoraUtc.Add(prazo);
            PagamentoAlteradoManualmenteEm = agoraUtc;
            PagamentoAlteradoManualmentePor = adminEmail.Trim();
            ObservacaoPagamento = motivoLimpo;
        }

        public void EstornarConsultaPassada(string adminEmail, string motivo, DateTime agoraUtc)
        {
            if (string.IsNullOrWhiteSpace(adminEmail))
                throw new DomainValidationException("Identificação do administrador é obrigatória.");
            if (string.IsNullOrWhiteSpace(motivo))
                throw new DomainValidationException("Informe o motivo do estorno/cancelamento.");
            var motivoLimpo = motivo.Trim();
            if (motivoLimpo.Length > MotivoTamanhoMaximo)
                throw new DomainValidationException($"O motivo deve ter no máximo {MotivoTamanhoMaximo} caracteres.");
            if (Status is not (StatusConsulta.Confirmada or StatusConsulta.Paga or StatusConsulta.AguardandoRemarcacao))
                throw new DomainValidationException("Apenas consultas pagas ou confirmadas podem ser estornadas.");
            if (DataHora > agoraUtc)
                throw new DomainValidationException("Use o cancelamento ou a reversão para pendente em consultas futuras.");

            Status = StatusConsulta.Cancelada;
            PagoEm = null;
            FormaPagamento = FormaPagamento.NaoInformada;
            Parcelas = null;
            CanceladaEm = agoraUtc;
            CanceladaPor = adminEmail.Trim();
            MotivoCancelamento = motivoLimpo;
            PagamentoAlteradoManualmenteEm = agoraUtc;
            PagamentoAlteradoManualmentePor = adminEmail.Trim();
            ObservacaoPagamento = motivoLimpo;
        }

        private void ValidarConfirmacaoManual(
            FormaPagamento formaPagamento,
            DateTime pagoEmUtc,
            string adminEmail,
            string? observacao,
            DateTime agoraUtc)
        {
            if (string.IsNullOrWhiteSpace(adminEmail))
                throw new DomainValidationException("Identificação do administrador é obrigatória.");
            if (!Enum.IsDefined(formaPagamento) || formaPagamento == FormaPagamento.NaoInformada)
                throw new DomainValidationException("Informe uma forma de pagamento válida.");
            if (!PodeConfirmarPagamentoManual())
                throw new DomainValidationException("Apenas consultas pendentes ou canceladas podem ter o pagamento confirmado manualmente.");
            if (pagoEmUtc > agoraUtc.AddMinutes(5))
                throw new DomainValidationException("A data do pagamento não pode estar no futuro.");
            if (!string.IsNullOrWhiteSpace(observacao) && observacao.Trim().Length > MotivoTamanhoMaximo)
                throw new DomainValidationException($"A observação deve ter no máximo {MotivoTamanhoMaximo} caracteres.");
        }

        private void DefinirDetalhesPagamento(FormaPagamento formaPagamento, int? parcelas)
        {
            FormaPagamento = formaPagamento;
            if (formaPagamento == FormaPagamento.CartaoCredito)
            {
                var qtd = parcelas ?? 1;
                if (qtd < ParcelasMinimo || qtd > ParcelasMaximo)
                    throw new DomainValidationException($"O número de parcelas deve estar entre {ParcelasMinimo} e {ParcelasMaximo}.");
                Parcelas = qtd;
            }
            else
            {
                Parcelas = null;
            }
        }
    }
}