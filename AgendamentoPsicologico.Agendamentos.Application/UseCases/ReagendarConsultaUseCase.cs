using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public record ResultadoReagendamento(
        bool Encontrada,
        DateTime? DataHoraAnterior,
        DateTime? NovaDataHora,
        DateTime? NovoFim,
        int QuantidadeReagendamentos,
        bool CancelamentoOnlineBloqueado);

    public class ReagendarConsultaUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly IAgendaPsicologoService _agendaService;
        private readonly ObterHorariosDisponiveisUseCase _obterHorariosUseCase;
        private readonly ITarefaRepository _tarefaRepository;
        private readonly IUnitOfWork _unitOfWork;

        public ReagendarConsultaUseCase(
            IConsultaRepository consultaRepository,
            IAgendaPsicologoService agendaService,
            ObterHorariosDisponiveisUseCase obterHorariosUseCase,
            ITarefaRepository tarefaRepository,
            IUnitOfWork unitOfWork)
        {
            _consultaRepository = consultaRepository;
            _agendaService = agendaService;
            _obterHorariosUseCase = obterHorariosUseCase;
            _tarefaRepository = tarefaRepository;
            _unitOfWork = unitOfWork;
        }

        // Retorna null quando a consulta não existe ou pertence a outro paciente (anti-IDOR).
        public async Task<IReadOnlyList<DateTime>?> ObterHorariosAsync(
            Guid consultaId,
            bool porAdmin,
            Guid? pacienteIdEsperado = null)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null || (!porAdmin && consulta.PacienteId != pacienteIdEsperado))
                return null;

            var agora = DateTime.UtcNow;
            if (porAdmin)
            {
                if (!consulta.PodeSerReagendadaPeloAdmin(agora))
                    throw new DomainValidationException("Apenas consultas futuras confirmadas ou pagas podem ser reagendadas.");
            }
            else
            {
                if (consulta.QuantidadeReagendamentos >= Consulta.LimiteReagendamentosPaciente)
                    throw new DomainValidationException("Esta consulta já foi reagendada uma vez. Para nova alteração, entre em contato com o consultório.");
                if (!consulta.PodeSerReagendadaPeloPaciente(agora))
                    throw new DomainValidationException("O reagendamento online pelo paciente deve ser feito com pelo menos 2 horas de antecedência. Entre em contato com o consultório.");
            }

            var inicioMinimo = porAdmin ? agora : agora.Add(Consulta.AntecedenciaMinimaReagendamentoPaciente);
            var horarios = await _obterHorariosUseCase.ExecutarAsync(
                consulta.PsicologoId,
                consulta.DuracaoMinutos,
                consultaIdIgnorar: consulta.Id,
                intervaloIgnorar: (consulta.DataHora, consulta.DataFim),
                inicioMinimoUtc: inicioMinimo);

            // Omite o horário atual da própria consulta
            return horarios.Where(h => h != consulta.DataHora).ToList();
        }

        // Retorna Encontrada=false quando a consulta não existe ou pertence a outro paciente (anti-IDOR).
        public async Task<ResultadoReagendamento> ExecutarAsync(
            Guid consultaId,
            DateTime novaDataHora,
            string reagendadaPor,
            bool porAdmin,
            Guid? pacienteIdEsperado = null)
        {
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await ProcessarAsync(consultaId, novaDataHora, reagendadaPor, porAdmin, pacienteIdEsperado);
                }
                catch (ConflitoConcorrenciaException) when (tentativa < 3)
                {
                    _unitOfWork.DescartarAlteracoes();
                }
            }
        }

        private async Task<ResultadoReagendamento> ProcessarAsync(
            Guid consultaId,
            DateTime novaDataHora,
            string reagendadaPor,
            bool porAdmin,
            Guid? pacienteIdEsperado)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null || (!porAdmin && consulta.PacienteId != pacienteIdEsperado))
                return new ResultadoReagendamento(false, null, null, null, 0, false);

            var agora = DateTime.UtcNow;
            var novaDataUtc = novaDataHora.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(novaDataHora, DateTimeKind.Utc)
                : novaDataHora.ToUniversalTime();

            if (novaDataUtc > agora.AddDays(AgendarConsultaUseCase.HorizonteMaximoDias))
                throw new DomainValidationException($"Só é possível reagendar para horários em até {AgendarConsultaUseCase.HorizonteMaximoDias} dias.");

            // Valida regras de domínio antes de consultar a API do Google
            consulta.ValidarReagendamento(novaDataUtc, reagendadaPor, porAdmin, agora);

            var dataAnterior = consulta.DataHora;
            var fimAnterior = consulta.DataFim;
            var novoFim = novaDataUtc.AddMinutes(consulta.DuracaoMinutos);

            // Valida disponibilidade no expediente + Google Agenda ignorando o intervalo antigo da própria consulta
            var horariosOferecidos = await _agendaService.ObterHorariosDisponiveisAsync(
                consulta.PsicologoId,
                novaDataUtc,
                novoFim,
                consulta.DuracaoMinutos,
                intervaloIgnorar: (dataAnterior, fimAnterior));

            if (!horariosOferecidos.Contains(novaDataUtc))
                throw new HorarioIndisponivelException();

            await _consultaRepository.ExpirarPendentesVencidasAsync(agora);

            // Ignora a própria consulta para permitir mover para um horário que sobrepõe o horário anterior
            if (await _consultaRepository.ExisteConsultaNoHorarioAsync(consulta.PsicologoId, novaDataUtc, novoFim, consultaIdIgnorar: consulta.Id))
                throw new HorarioIndisponivelException();

            consulta.Reagendar(novaDataUtc, reagendadaPor, porAdmin, agora);

            // Efeitos externos rodam pela fila (outbox) na mesma transação do reagendamento
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.AtualizarEventoAgenda, consulta.Id));
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.EnviarEmailReagendamento, consulta.Id));
            if (!porAdmin)
                _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.AvisarPsicologoReagendamento, consulta.Id));

            // A constraint EXCLUDE do PostgreSQL também garante proteção em corrida simultânea
            await _unitOfWork.SalvarAsync();

            return new ResultadoReagendamento(
                true,
                consulta.DataHoraAnterior,
                consulta.DataHora,
                consulta.DataFim,
                consulta.QuantidadeReagendamentos,
                consulta.CancelamentoOnlineBloqueado);
        }
    }
}
