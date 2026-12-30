using System;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class AgendarConsultaUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly IPacienteRepository _pacienteRepository;
        private readonly IAgendaPsicologoService _agendaPsicologoService;
        private readonly PsicologoAtual _psicologoAtual;

        // Injeção de Dependência da interface (a implementação real virá da Infraestrutura)
        public AgendarConsultaUseCase(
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

        // Limites contra abuso de reserva de agenda (slot hoarding)
        public const int MaximoPendentesPorPaciente = 2;
        public const int HorizonteMaximoDias = 45;
        public const int MaximoSessoesPorPacote = 10;

        public async Task<Consulta> ExecutarAsync(Guid pacienteId, Guid psicologoId, DateTime dataHora, int? duracaoMinutos = null)
        {
            var agora = DateTime.UtcNow;

            // 0. Valor e duração vêm do cadastro do paciente / tabela de durações do psicólogo
            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);
            if (paciente == null)
                throw new CadastroIncompletoException();
            if (paciente.EstaExcluido)
                throw new PacienteDesativadoException("Seu cadastro não está disponível no momento. Entre em contato com o consultório.");
            if (!paciente.Ativo)
                throw new PacienteDesativadoException();

            var psicologo = await _psicologoAtual.ObterAsync();
            var duracaoEscolhida = duracaoMinutos ?? paciente.DuracaoMinutos;
            var valorSessao = psicologo.ObterValorParaDuracao(paciente, duracaoEscolhida);

            if (dataHora > agora.AddDays(HorizonteMaximoDias))
                throw new DomainValidationException($"Só é possível agendar com até {HorizonteMaximoDias} dias de antecedência.");

            var fim = dataHora.AddMinutes(duracaoEscolhida);

            // 1. O horário precisa ser um dos oferecidos (expediente + Google Agenda) para a duração escolhida
            var horariosOferecidos = await _agendaPsicologoService.ObterHorariosDisponiveisAsync(psicologoId, dataHora, fim, duracaoEscolhida);
            if (!horariosOferecidos.Contains(dataHora))
                throw new HorarioIndisponivelException();

            // 2. Libera slots de pendentes vencidas antes da checagem (o banco também as consideraria ocupadas)
            await _consultaRepository.ExpirarPendentesVencidasAsync(agora);

            // 2b. Limita quantas reservas pendentes (não pagas) um mesmo paciente pode manter simultaneamente
            if (await _consultaRepository.ContarPendentesAtivasDoPacienteAsync(pacienteId, agora) >= MaximoPendentesPorPaciente)
                throw new DomainValidationException("Você já possui agendamentos aguardando pagamento. Conclua o pagamento ou aguarde a expiração antes de reservar novos horários.");

            // 3. Valida se não há sobreposição com outra consulta
            if (await _consultaRepository.ExisteConsultaNoHorarioAsync(psicologoId, dataHora, fim))
                throw new HorarioIndisponivelException();

            // 4. Cria a entidade de domínio (aqui as regras de negócio do construtor são validadas)
            var novaConsulta = new Consulta(pacienteId, paciente.Nome, paciente.Email, psicologoId, dataHora, valorSessao, duracaoEscolhida);

            // 5. Persiste a intenção de agendamento no banco (Status Pendente).
            // Corrida entre dois pedidos simultâneos é barrada pela constraint de sobreposição e vira HorarioIndisponivelException.
            await _consultaRepository.SalvarAsync(novaConsulta);

            // Retorna a consulta para que o Controller possa gerar o Pix na próxima etapa
            return novaConsulta;
        }
    }
}
