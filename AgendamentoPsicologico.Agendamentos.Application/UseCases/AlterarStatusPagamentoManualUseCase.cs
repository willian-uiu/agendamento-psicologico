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
    public record ConfirmarPagamentoManualInput(
        FormaPagamento FormaPagamento,
        DateTime? PagoEmUtc,
        string? Observacao,
        bool NotificarEAgenda = true,
        bool AplicarAoPacote = true);

    public record ResultadoConfirmacaoManual(
        bool Encontrada,
        int QuantidadeConfirmada,
        int QuantidadeAguardandoRemarcacao,
        string StatusFinal);

    public record ResultadoReversaoManual(
        bool Encontrada,
        DateTime NovoExpiraEm);

    public record ConsultaPendenteResumo(
        Guid ConsultaId,
        Guid PacienteId,
        string NomePaciente,
        DateTime DataHora,
        int DuracaoMinutos,
        decimal Valor,
        DateTime ExpiraEm,
        Guid? PacoteId);

    public class AlterarStatusPagamentoManualUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly ITarefaRepository _tarefaRepository;
        private readonly IPendenciaRepository _pendenciaRepository;
        private readonly IUnitOfWork _unitOfWork;

        public AlterarStatusPagamentoManualUseCase(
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

        public async Task<ResultadoConfirmacaoManual> ConfirmarAsync(
            Guid consultaId,
            ConfirmarPagamentoManualInput input,
            string adminEmail,
            DateTime? agoraUtc = null)
        {
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await ExecutarConfirmacaoAsync(consultaId, input, adminEmail, agoraUtc ?? DateTime.UtcNow);
                }
                catch (ConflitoConcorrenciaException) when (tentativa < 3)
                {
                    _unitOfWork.DescartarAlteracoes();
                }
            }
        }

        public async Task<ResultadoReversaoManual> ReverterParaPendenteAsync(
            Guid consultaId,
            string adminEmail,
            string motivo,
            DateTime? agoraUtc = null)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null)
                return new ResultadoReversaoManual(false, default);

            var referencia = agoraUtc ?? DateTime.UtcNow;
            consulta.ReverterPagamentoParaPendente(adminEmail, motivo, referencia);

            // Remove evento do Google Agenda para não manter sessão sem pagamento confirmado ocupando o calendário
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.RemoverEventoAgenda, consulta.Id));
            await _unitOfWork.SalvarAsync();

            return new ResultadoReversaoManual(true, consulta.ExpiraEm);
        }

        public async Task<bool> EstornarPassadaAsync(
            Guid consultaId,
            string adminEmail,
            string motivo,
            DateTime? agoraUtc = null)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null)
                return false;

            consulta.EstornarConsultaPassada(adminEmail, motivo, agoraUtc ?? DateTime.UtcNow);
            await _unitOfWork.SalvarAsync();
            return true;
        }

        public async Task<IReadOnlyList<ConsultaPendenteResumo>> ListarPendentesAtivasAsync(Guid psicologoId, DateTime? agoraUtc = null)
        {
            var pendentes = await _consultaRepository.ObterPendentesAtivasPorPsicologoAsync(psicologoId, agoraUtc ?? DateTime.UtcNow);
            return pendentes
                .Select(c => new ConsultaPendenteResumo(
                    c.Id,
                    c.PacienteId,
                    c.NomePaciente,
                    c.DataHora,
                    c.DuracaoMinutos,
                    c.Valor,
                    c.ExpiraEm,
                    c.PacoteId))
                .ToList();
        }

        private async Task<ResultadoConfirmacaoManual> ExecutarConfirmacaoAsync(
            Guid consultaId,
            ConfirmarPagamentoManualInput input,
            string adminEmail,
            DateTime agoraUtc)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null)
                return new ResultadoConfirmacaoManual(false, 0, 0, string.Empty);

            var pagoEmUtc = input.PagoEmUtc.HasValue
                ? DateTime.SpecifyKind(input.PagoEmUtc.Value.ToUniversalTime(), DateTimeKind.Utc)
                : agoraUtc;

            List<Guid> alvoIds;
            if (input.AplicarAoPacote && consulta.PacoteId.HasValue)
            {
                var doPacote = await _consultaRepository.ObterPorPacoteIdAsync(consulta.PacoteId.Value);
                alvoIds = doPacote
                    .Where(c => c.Status == StatusConsulta.Pendente || c.Id == consulta.Id)
                    .Select(c => c.Id)
                    .Distinct()
                    .ToList();
            }
            else
            {
                alvoIds = [consulta.Id];
            }

            var confirmadas = 0;
            var aguardando = 0;

            foreach (var id in alvoIds)
            {
                var item = await _consultaRepository.ObterPorIdAsync(id);
                if (item == null) continue;

                var eraCanceladaFutura = item.Status == StatusConsulta.Cancelada && item.DataHora > agoraUtc;
                var ehFutura = item.DataHora > agoraUtc;

                if (eraCanceladaFutura)
                {
                    var ocupado = await _consultaRepository.ExisteConsultaNoHorarioAsync(
                        item.PsicologoId, item.DataHora, item.DataFim, item.Id);

                    if (!ocupado)
                    {
                        item.ConfirmarPagamentoManual(input.FormaPagamento, pagoEmUtc, adminEmail, input.Observacao, agoraUtc);
                        if (input.NotificarEAgenda)
                            EnfileirarConfirmacao(item);

                        try
                        {
                            await _unitOfWork.SalvarAsync();
                            confirmadas++;
                            continue;
                        }
                        catch (HorarioIndisponivelException)
                        {
                            _unitOfWork.DescartarAlteracoes();
                            item = await _consultaRepository.ObterPorIdAsync(id);
                            if (item == null) continue;
                        }
                    }

                    // Horário ocupado após expiração: grava pagamento e abre pendência para remarcação
                    item.MarcarAguardandoRemarcacaoManual(input.FormaPagamento, pagoEmUtc, adminEmail, input.Observacao, agoraUtc);
                    var pendencia = new Pendencia(
                        TipoPendencia.PagaSemHorario,
                        item.Id,
                        $"Pagamento manual de {item.Valor.ToString("C", Formatacao.PtBr)} confirmado após expiração, mas o horário já está ocupado. Remarque a consulta.");
                    _pendenciaRepository.Adicionar(pendencia);
                    await _unitOfWork.SalvarAsync();
                    aguardando++;
                }
                else
                {
                    item.ConfirmarPagamentoManual(input.FormaPagamento, pagoEmUtc, adminEmail, input.Observacao, agoraUtc);
                    if (input.NotificarEAgenda && ehFutura)
                        EnfileirarConfirmacao(item);

                    await _unitOfWork.SalvarAsync();
                    confirmadas++;
                }
            }

            var statusFinal = aguardando > 0 && confirmadas == 0
                ? StatusConsulta.AguardandoRemarcacao.ToString()
                : StatusConsulta.Confirmada.ToString();

            return new ResultadoConfirmacaoManual(true, confirmadas, aguardando, statusFinal);
        }

        private void EnfileirarConfirmacao(Consulta consulta)
        {
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.CriarEventoAgenda, consulta.Id));
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.EnviarEmailConfirmacao, consulta.Id));
        }
    }
}
