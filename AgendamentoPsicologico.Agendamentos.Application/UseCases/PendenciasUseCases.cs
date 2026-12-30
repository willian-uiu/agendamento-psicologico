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
    public class PendenciasUseCase
    {
        private readonly IPendenciaRepository _pendenciaRepository;
        private readonly ITarefaRepository _tarefaRepository;
        private readonly IConsultaRepository _consultaRepository;
        private readonly IAgendaPsicologoService _agendaService;
        private readonly ObterHorariosDisponiveisUseCase _horariosUseCase;
        private readonly IUnitOfWork _unitOfWork;
        private readonly AgendaOptions _agenda;

        public PendenciasUseCase(
            IPendenciaRepository pendenciaRepository,
            ITarefaRepository tarefaRepository,
            IConsultaRepository consultaRepository,
            IAgendaPsicologoService agendaService,
            ObterHorariosDisponiveisUseCase horariosUseCase,
            IUnitOfWork unitOfWork,
            AgendaOptions agenda)
        {
            _pendenciaRepository = pendenciaRepository;
            _tarefaRepository = tarefaRepository;
            _consultaRepository = consultaRepository;
            _agendaService = agendaService;
            _horariosUseCase = horariosUseCase;
            _unitOfWork = unitOfWork;
            _agenda = agenda;
        }

        public Task<IReadOnlyList<PendenciaComConsulta>> ListarAsync(bool abertas) =>
            _pendenciaRepository.ListarAsync(abertas, abertas ? 200 : 50);

        public Task<int> ContarAbertasAsync() => _pendenciaRepository.ContarAbertasAsync();

        public async Task ResolverAsync(Guid pendenciaId, string adminEmail, string? observacao)
        {
            var pendencia = await ObterAbertaAsync(pendenciaId);
            pendencia.Resolver(adminEmail, observacao);
            await _unitOfWork.SalvarAsync();
        }

        // Falha de Google/e-mail: agenda nova execução na fila. Se falhar de novo, nova pendência é aberta.
        public async Task TentarNovamenteAsync(Guid pendenciaId, string adminEmail)
        {
            var pendencia = await ObterAbertaAsync(pendenciaId);
            var consulta = await _consultaRepository.ObterPorIdAsync(pendencia.ConsultaId)
                ?? throw new DomainValidationException("Consulta não encontrada.");

            var tipoTarefa = pendencia.Tipo switch
            {
                TipoPendencia.FalhaAgendaGoogle => consulta.Status == StatusConsulta.Cancelada
                    ? TipoTarefa.RemoverEventoAgenda
                    : TipoTarefa.CriarEventoAgenda,
                TipoPendencia.FalhaEmailPaciente => consulta.Status switch
                {
                    StatusConsulta.AguardandoRemarcacao => TipoTarefa.EnviarEmailPagamentoSemHorario,
                    StatusConsulta.Cancelada => TipoTarefa.EnviarEmailCancelamento,
                    _ => TipoTarefa.EnviarEmailConfirmacao
                },
                TipoPendencia.ConsultaCanceladaPaga => throw new DomainValidationException("Use 'Marcar como resolvida' após estornar ou combinar o crédito com o paciente."),
                _ => throw new DomainValidationException("Para pagamento sem horário, use Remarcar ou Marcar como resolvida.")
            };

            _tarefaRepository.Adicionar(new Tarefa(tipoTarefa, consulta.Id));
            pendencia.Resolver(adminEmail, "Nova tentativa solicitada pelo painel.");
            await _unitOfWork.SalvarAsync();
        }

        public async Task<IEnumerable<DateTime>> ObterHorariosParaRemarcarAsync(Guid pendenciaId)
        {
            var consulta = await ObterConsultaParaRemarcarAsync(pendenciaId);
            return await _horariosUseCase.ExecutarAsync(consulta.PsicologoId, consulta.DuracaoMinutos);
        }

        public async Task RemarcarAsync(Guid pendenciaId, DateTime novaDataHora, string adminEmail)
        {
            var pendencia = await ObterAbertaAsync(pendenciaId);
            var consulta = await ObterConsultaParaRemarcarAsync(pendenciaId);
            var fim = novaDataHora.AddMinutes(consulta.DuracaoMinutos);

            // Mesmas regras do agendamento do paciente: horário ofertado e sem sobreposição
            var ofertados = await _agendaService.ObterHorariosDisponiveisAsync(consulta.PsicologoId, novaDataHora, fim, consulta.DuracaoMinutos);
            if (!ofertados.Contains(novaDataHora)
                || await _consultaRepository.ExisteConsultaNoHorarioAsync(consulta.PsicologoId, novaDataHora, fim))
                throw new HorarioIndisponivelException();

            consulta.Remarcar(novaDataHora);
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.CriarEventoAgenda, consulta.Id));
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.EnviarEmailConfirmacao, consulta.Id));
            var local = TimeZoneInfo.ConvertTimeFromUtc(novaDataHora, _agenda.ObterFusoHorario());
            pendencia.Resolver(adminEmail, $"Remarcada para {local.ToString("dd/MM/yyyy HH:mm", Formatacao.PtBr)}.");
            await _unitOfWork.SalvarAsync();
        }

        private async Task<Pendencia> ObterAbertaAsync(Guid pendenciaId)
        {
            var pendencia = await _pendenciaRepository.ObterPorIdAsync(pendenciaId)
                ?? throw new DomainValidationException("Pendência não encontrada.");
            if (!pendencia.Aberta)
                throw new DomainValidationException("Esta pendência já foi resolvida.");
            return pendencia;
        }

        private async Task<Consulta> ObterConsultaParaRemarcarAsync(Guid pendenciaId)
        {
            var pendencia = await ObterAbertaAsync(pendenciaId);
            if (pendencia.Tipo != TipoPendencia.PagaSemHorario)
                throw new DomainValidationException("Só pagamentos sem horário podem ser remarcados por aqui.");

            var consulta = await _consultaRepository.ObterPorIdAsync(pendencia.ConsultaId)
                ?? throw new DomainValidationException("Consulta não encontrada.");
            if (consulta.Status != StatusConsulta.AguardandoRemarcacao)
                throw new DomainValidationException("Esta consulta não está aguardando remarcação.");
            return consulta;
        }
    }
}
