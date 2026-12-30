using System;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public record ResultadoCancelamento(bool Encontrada, bool EstavaPaga);

    public class CancelarConsultaUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly ITarefaRepository _tarefaRepository;
        private readonly IPendenciaRepository _pendenciaRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly AgendaOptions _agenda;

        public CancelarConsultaUseCase(
            IConsultaRepository consultaRepository,
            ITarefaRepository tarefaRepository,
            IPendenciaRepository pendenciaRepository,
            IUnitOfWork unitOfWork,
            AgendaOptions agenda)
        {
            _consultaRepository = consultaRepository;
            _tarefaRepository = tarefaRepository;
            _pendenciaRepository = pendenciaRepository;
            _unitOfWork = unitOfWork;
            _agenda = agenda;
        }

        // Retorna Encontrada=false quando a consulta não existe ou pertence a outro paciente (anti-IDOR).
        public async Task<ResultadoCancelamento> ExecutarAsync(
            Guid consultaId,
            string canceladaPor,
            string? motivo,
            bool porAdmin,
            Guid? pacienteIdEsperado = null)
        {
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await ProcessarAsync(consultaId, canceladaPor, motivo, porAdmin, pacienteIdEsperado);
                }
                catch (ConflitoConcorrenciaException) when (tentativa < 3)
                {
                    _unitOfWork.DescartarAlteracoes();
                }
            }
        }

        private async Task<ResultadoCancelamento> ProcessarAsync(
            Guid consultaId,
            string canceladaPor,
            string? motivo,
            bool porAdmin,
            Guid? pacienteIdEsperado)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null || (!porAdmin && consulta.PacienteId != pacienteIdEsperado))
                return new ResultadoCancelamento(false, false);

            var agora = DateTime.UtcNow;
            var estavaPaga = consulta.Cancelar(canceladaPor, motivo, porAdmin, agora);

            // Se era uma reserva Pendente de um pacote (ainda não paga), cancela as demais sessões pendentes do mesmo pacote
            // para evitar divergência com o Pix único gerado para o pacote e liberar todos os horários reservados.
            if (!estavaPaga && consulta.PacoteId.HasValue)
            {
                var irmas = await _consultaRepository.ObterPorPacoteIdAsync(consulta.PacoteId.Value);
                foreach (var irma in irmas.Where(c => c.Id != consulta.Id && c.Status == StatusConsulta.Pendente))
                {
                    if (irma.DataHora > agora)
                        irma.Cancelar(canceladaPor, motivo, porAdmin, agora);
                    else
                        irma.Expirar();
                }
            }

            if (estavaPaga)
            {
                // Efeitos externos rodam pela fila (outbox) na mesma transação do cancelamento
                _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.RemoverEventoAgenda, consulta.Id));
                _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.EnviarEmailCancelamento, consulta.Id));

                var origem = porAdmin ? $"profissional ({canceladaPor})" : $"paciente ({canceladaPor})";
                var dataLocal = TimeZoneInfo.ConvertTimeFromUtc(consulta.DataHora, _agenda.ObterFusoHorario())
                    .ToString("dd/MM/yyyy HH:mm", Formatacao.PtBr);
                var trechoMotivo = string.IsNullOrWhiteSpace(consulta.MotivoCancelamento)
                    ? string.Empty
                    : $" Motivo: {consulta.MotivoCancelamento}.";

                var descricao = $"Consulta de {dataLocal} ({consulta.Valor.ToString("C", Formatacao.PtBr)}) cancelada por {origem}.{trechoMotivo} Verifique o estorno do Pix ou combine reagendamento.";
                if (descricao.Length > 2000)
                    descricao = descricao[..2000];

                var pendencia = new Pendencia(TipoPendencia.ConsultaCanceladaPaga, consulta.Id, descricao);
                _pendenciaRepository.Adicionar(pendencia);
                _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.AvisarPsicologoPendencia, consulta.Id, pendencia.Id));
            }

            await _unitOfWork.SalvarAsync();
            return new ResultadoCancelamento(true, estavaPaga);
        }
    }
}
