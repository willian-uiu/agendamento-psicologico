using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public record ResultadoAgendamentoPacote(
        Guid? PacoteId,
        IReadOnlyList<Consulta> Consultas,
        decimal ValorUnitarioOriginal,
        decimal ValorUnitarioComDesconto,
        decimal DescontoPercentual,
        decimal ValorTotal,
        int DuracaoMinutos,
        DateTime ExpiraEm);

    public class AgendarPacoteUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly IPacienteRepository _pacienteRepository;
        private readonly IAgendaPsicologoService _agendaPsicologoService;
        private readonly PsicologoAtual _psicologoAtual;

        public AgendarPacoteUseCase(
            IConsultaRepository consultaRepository,
            IPacienteRepository pacienteRepository,
            IAgendaPsicologoService agendaPsicologoService,
            PsicologoAtual psicologoAtual)
        {
            _consultaRepository = consultaRepository;
            _pacienteRepository = pacienteRepository;
            _agendaPsicologoService = agendaPsicologoService;
            _psicologoAtual = psicologoAtual;
        }

        public async Task<ResultadoAgendamentoPacote> ExecutarAsync(
            Guid pacienteId,
            Guid psicologoId,
            IReadOnlyList<DateTime> datasHoras,
            int? duracaoMinutos = null)
        {
            if (datasHoras == null || datasHoras.Count == 0)
                throw new DomainValidationException("Selecione pelo menos um horário para agendar.");

            if (datasHoras.Count > AgendarConsultaUseCase.MaximoSessoesPorPacote)
                throw new DomainValidationException($"É possível agendar no máximo {AgendarConsultaUseCase.MaximoSessoesPorPacote} sessões por vez.");

            var agora = DateTime.UtcNow;

            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);
            if (paciente == null)
                throw new CadastroIncompletoException();
            if (paciente.EstaExcluido)
                throw new PacienteDesativadoException("Seu cadastro não está disponível no momento. Entre em contato com o consultório.");
            if (!paciente.Ativo)
                throw new PacienteDesativadoException();

            var psicologo = await _psicologoAtual.ObterAsync();
            var duracaoEscolhida = duracaoMinutos ?? paciente.DuracaoMinutos;
            var valorUnitarioOriginal = psicologo.ObterValorParaDuracao(paciente, duracaoEscolhida);

            var ordenadas = datasHoras
                .Select(d => d.Kind == DateTimeKind.Utc ? d : d.ToUniversalTime())
                .OrderBy(d => d)
                .ToList();

            var limiteHorizonte = agora.AddDays(AgendarConsultaUseCase.HorizonteMaximoDias);
            var duracao = TimeSpan.FromMinutes(duracaoEscolhida);

            for (int i = 0; i < ordenadas.Count; i++)
            {
                var inicioSlot = ordenadas[i];
                if (inicioSlot <= agora)
                    throw new DomainValidationException("Todos os horários selecionados devem estar no futuro.");
                if (inicioSlot > limiteHorizonte)
                    throw new DomainValidationException($"Só é possível agendar com até {AgendarConsultaUseCase.HorizonteMaximoDias} dias de antecedência.");

                if (i > 0)
                {
                    var fimAnterior = ordenadas[i - 1].Add(duracao);
                    if (inicioSlot < fimAnterior)
                        throw new DomainValidationException("Os horários selecionados no pacote não podem se sobrepor.");
                }
            }

            // 1. Consulta a agenda do Google uma única vez cobrindo todo o intervalo do pacote
            var inicioBusca = ordenadas[0];
            var fimBusca = ordenadas[^1].Add(duracao);
            var horariosOferecidos = (await _agendaPsicologoService.ObterHorariosDisponiveisAsync(
                psicologoId, inicioBusca, fimBusca, duracaoEscolhida)).ToHashSet();

            foreach (var horario in ordenadas)
            {
                if (!horariosOferecidos.Contains(horario))
                    throw new HorarioIndisponivelException();
            }

            // 2. Libera pendentes vencidas e valida limite de checkouts pendentes simultâneos
            await _consultaRepository.ExpirarPendentesVencidasAsync(agora);

            if (await _consultaRepository.ContarPendentesAtivasDoPacienteAsync(pacienteId, agora) >= AgendarConsultaUseCase.MaximoPendentesPorPaciente)
                throw new DomainValidationException("Você já possui agendamentos aguardando pagamento. Conclua o pagamento ou aguarde a expiração antes de reservar novos horários.");

            // 3. Checa conflito no banco para todos os slots antes de gravar
            foreach (var horario in ordenadas)
            {
                if (await _consultaRepository.ExisteConsultaNoHorarioAsync(psicologoId, horario, horario.Add(duracao)))
                    throw new HorarioIndisponivelException();
            }

            // 4. Calcula desconto conforme a regra configurada (sessões abaixo de 50 min nunca recebem desconto de pacote)
            var descontoPercentual = psicologo.CalcularDescontoPacote(ordenadas.Count, duracaoEscolhida);
            var valorUnitarioComDesconto = psicologo.CalcularValorUnitarioPacote(valorUnitarioOriginal, ordenadas.Count, duracaoEscolhida);

            Guid? pacoteId = ordenadas.Count > 1 ? Guid.NewGuid() : null;
            var expiraEm = agora.Add(Consulta.PrazoPagamento);

            var consultas = ordenadas
                .Select(horario => new Consulta(
                    pacienteId,
                    paciente.Nome,
                    paciente.Email,
                    psicologoId,
                    horario,
                    valorUnitarioComDesconto,
                    duracaoEscolhida,
                    pacoteId,
                    descontoPercentual,
                    expiraEm))
                .ToList();

            // 5. Persiste todas em uma única transação (EXCLUDE constraint garante atomicidade contra corrida)
            await _consultaRepository.SalvarVariasAsync(consultas);

            var valorTotal = consultas.Sum(c => c.Valor);

            return new ResultadoAgendamentoPacote(
                PacoteId: pacoteId,
                Consultas: consultas,
                ValorUnitarioOriginal: valorUnitarioOriginal,
                ValorUnitarioComDesconto: valorUnitarioComDesconto,
                DescontoPercentual: descontoPercentual,
                ValorTotal: valorTotal,
                DuracaoMinutos: duracaoEscolhida,
                ExpiraEm: expiraEm);
        }
    }
}
