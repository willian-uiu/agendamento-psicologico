using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public enum ResultadoConfirmacao
    {
        Confirmada,
        ReativadaAposExpiracao,
        AguardandoRemarcacao,
        JaProcessada
    }

    public class ConfirmarPagamentoUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly ITarefaRepository _tarefaRepository;
        private readonly IPendenciaRepository _pendenciaRepository;
        private readonly IUnitOfWork _unitOfWork;

        public ConfirmarPagamentoUseCase(
            IConsultaRepository consultaRepository,
            ITarefaRepository tarefaRepository,
            IPendenciaRepository pendenciaRepository,
            IUnitOfWork unitOfWork)
        {
            _consultaRepository = consultaRepository;
            _tarefaRepository = tarefaRepository;
            _pendenciaRepository = pendenciaRepository;
            _unitOfWork = unitOfWork;
        }

        // O pagamento é gravado primeiro e nunca depende do Google/e-mail: esses efeitos vão para a fila
        // de tarefas na mesma transação e são executados em segundo plano com novas tentativas.
        public async Task<ResultadoConfirmacao> ExecutarAsync(
            Guid consultaId,
            decimal? valorPago = null,
            string? moeda = null,
            FormaPagamento formaPagamento = FormaPagamento.Pix,
            int? parcelas = null)
        {
            // Conflito de concorrência = outra operação gravou a consulta ao mesmo tempo (webhook duplicado
            // ou o job de expiração). Relê o estado atual e reprocessa: assim um pagamento nunca é perdido.
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await ProcessarAsync(consultaId, valorPago, moeda, formaPagamento, parcelas);
                }
                catch (ConflitoConcorrenciaException) when (tentativa < 3)
                {
                    _unitOfWork.DescartarAlteracoes();
                }
            }
        }

        private async Task<ResultadoConfirmacao> ProcessarAsync(
            Guid consultaId,
            decimal? valorPago,
            string? moeda,
            FormaPagamento formaPagamento,
            int? parcelas)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);

            if (consulta == null)
            {
                // Se o external_reference não corresponde a uma consulta avulsa, tenta localizar um pacote
                var consultasPacote = await _consultaRepository.ObterPorPacoteIdAsync(consultaId);
                if (consultasPacote.Count == 0)
                    throw new DomainValidationException("Consulta não encontrada.");

                return await ProcessarPacoteAsync(consultaId, consultasPacote, valorPago, moeda, formaPagamento, parcelas);
            }

            if (consulta.Status is StatusConsulta.Pendente or StatusConsulta.Cancelada)
            {
                if (!string.IsNullOrWhiteSpace(moeda) && !string.Equals(moeda, "BRL", StringComparison.OrdinalIgnoreCase))
                    throw new DomainValidationException("Moeda do pagamento inválida para confirmação da consulta.");

                if (valorPago.HasValue && valorPago.Value < consulta.Valor)
                    throw new DomainValidationException("Valor pago inferior ao valor da consulta.");
            }

            switch (consulta.Status)
            {
                case StatusConsulta.Pendente:
                    consulta.RegistrarPagamento(formaPagamento, parcelas);
                    consulta.ConfirmarAgendamento();
                    EnfileirarConfirmacao(consulta);
                    await _unitOfWork.SalvarAsync();
                    return ResultadoConfirmacao.Confirmada;

                case StatusConsulta.Cancelada:
                    return await TratarPagamentoTardioAsync(consulta, formaPagamento, parcelas);

                default:
                    // Idempotência: webhook duplicado do Mercado Pago é ignorado sem erro (200 OK)
                    return ResultadoConfirmacao.JaProcessada;
            }
        }

        private async Task<ResultadoConfirmacao> ProcessarPacoteAsync(
            Guid pacoteId,
            IReadOnlyList<Consulta> consultas,
            decimal? valorPago,
            string? moeda,
            FormaPagamento formaPagamento,
            int? parcelas)
        {
            var pendentesOuCanceladas = consultas
                .Where(c => c.Status is StatusConsulta.Pendente or StatusConsulta.Cancelada)
                .ToList();

            if (pendentesOuCanceladas.Count == 0)
                return ResultadoConfirmacao.JaProcessada;

            if (!string.IsNullOrWhiteSpace(moeda) && !string.Equals(moeda, "BRL", StringComparison.OrdinalIgnoreCase))
                throw new DomainValidationException("Moeda do pagamento inválida para confirmação do pacote.");

            var valorTotalPacote = consultas.Sum(c => c.Valor);
            if (valorPago.HasValue && valorPago.Value < valorTotalPacote)
                throw new DomainValidationException("Valor pago inferior ao valor total do pacote.");

            // Caminho normal: todas pendentes -> confirma atomicamente em uma única transação
            if (pendentesOuCanceladas.All(c => c.Status == StatusConsulta.Pendente))
            {
                foreach (var c in pendentesOuCanceladas)
                {
                    c.RegistrarPagamento(formaPagamento, parcelas);
                    c.ConfirmarAgendamento();
                    EnfileirarConfirmacao(c);
                }

                await _unitOfWork.SalvarAsync();
                return ResultadoConfirmacao.Confirmada;
            }

            // Caminho tardio/misto: processa cada sessão pendente ou expirada garantindo que nenhuma se perca em caso de corrida
            var teveAguardandoRemarcacao = false;
            var teveReativacao = false;
            var ids = pendentesOuCanceladas.Select(c => c.Id).ToList();

            foreach (var id in ids)
            {
                var item = await _consultaRepository.ObterPorIdAsync(id);
                if (item == null) continue;

                if (item.Status == StatusConsulta.Pendente)
                {
                    item.RegistrarPagamento(formaPagamento, parcelas);
                    item.ConfirmarAgendamento();
                    EnfileirarConfirmacao(item);
                    await _unitOfWork.SalvarAsync();
                }
                else if (item.Status == StatusConsulta.Cancelada)
                {
                    var resItem = await TratarPagamentoTardioAsync(item, formaPagamento, parcelas);
                    if (resItem == ResultadoConfirmacao.AguardandoRemarcacao)
                        teveAguardandoRemarcacao = true;
                    else if (resItem == ResultadoConfirmacao.ReativadaAposExpiracao)
                        teveReativacao = true;
                }
            }

            if (teveAguardandoRemarcacao) return ResultadoConfirmacao.AguardandoRemarcacao;
            if (teveReativacao) return ResultadoConfirmacao.ReativadaAposExpiracao;
            return ResultadoConfirmacao.Confirmada;
        }

        private async Task<ResultadoConfirmacao> TratarPagamentoTardioAsync(
            Consulta consulta,
            FormaPagamento formaPagamento,
            int? parcelas)
        {
            var horarioLivre = consulta.DataHora > DateTime.UtcNow
                && !await _consultaRepository.ExisteConsultaNoHorarioAsync(consulta.PsicologoId, consulta.DataHora, consulta.DataFim);

            if (horarioLivre)
            {
                consulta.ReativarAposPagamentoTardio(formaPagamento, parcelas);
                EnfileirarConfirmacao(consulta);
                try
                {
                    await _unitOfWork.SalvarAsync();
                    return ResultadoConfirmacao.ReativadaAposExpiracao;
                }
                catch (HorarioIndisponivelException)
                {
                    // Corrida: alguém ocupou o horário entre a checagem e a gravação. Descarta o que
                    // não foi gravado e segue para "aguardando remarcação" com a consulta recarregada.
                    var id = consulta.Id;
                    _unitOfWork.DescartarAlteracoes();
                    consulta = await _consultaRepository.ObterPorIdAsync(id);
                }
            }

            consulta.MarcarAguardandoRemarcacao(formaPagamento, parcelas);
            var pendencia = new Pendencia(
                TipoPendencia.PagaSemHorario,
                consulta.Id,
                $"Pagamento de {consulta.Valor.ToString("C", Formatacao.PtBr)} recebido depois do prazo e o horário já estava ocupado. Remarque a consulta ou devolva o valor.");
            _pendenciaRepository.Adicionar(pendencia);
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.EnviarEmailPagamentoSemHorario, consulta.Id));
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.AvisarPsicologoPendencia, consulta.Id, pendencia.Id));
            await _unitOfWork.SalvarAsync();
            return ResultadoConfirmacao.AguardandoRemarcacao;
        }

        private void EnfileirarConfirmacao(Consulta consulta)
        {
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.CriarEventoAgenda, consulta.Id));
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.EnviarEmailConfirmacao, consulta.Id));
        }
    }
}
