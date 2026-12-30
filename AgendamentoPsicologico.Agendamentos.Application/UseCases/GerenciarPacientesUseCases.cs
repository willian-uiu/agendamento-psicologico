using System;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.ReadModels;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class ListarPacientesUseCase
    {
        private const int TamanhoPaginaMaximo = 100;
        private readonly IPacienteRepository _pacienteRepository;

        public ListarPacientesUseCase(IPacienteRepository pacienteRepository)
        {
            _pacienteRepository = pacienteRepository;
        }

        public Task<PaginaResultado<PacienteResumo>> ExecutarAsync(FiltroPacientes filtro)
        {
            var normalizado = filtro with
            {
                Busca = string.IsNullOrWhiteSpace(filtro.Busca) ? null : filtro.Busca.Trim(),
                Pagina = Math.Max(1, filtro.Pagina),
                TamanhoPagina = Math.Clamp(filtro.TamanhoPagina, 1, TamanhoPaginaMaximo)
            };
            return _pacienteRepository.ListarAsync(normalizado);
        }
    }

    public class ObterPacienteDetalheUseCase
    {
        private readonly IPacienteRepository _pacienteRepository;
        private readonly IConsultaRepository _consultaRepository;
        private readonly IEvolucaoClinicaRepository _evolucaoRepository;

        public ObterPacienteDetalheUseCase(
            IPacienteRepository pacienteRepository,
            IConsultaRepository consultaRepository,
            IEvolucaoClinicaRepository evolucaoRepository)
        {
            _pacienteRepository = pacienteRepository;
            _consultaRepository = consultaRepository;
            _evolucaoRepository = evolucaoRepository;
        }

        public async Task<PacienteDetalhe?> ExecutarAsync(Guid pacienteId, Guid psicologoId)
        {
            // Usa IgnoreQueryFilters para permitir acesso somente leitura ao prontuário (CFP 5 anos) e links de pendências
            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);
            if (paciente == null)
                return null;

            var consultas = await _consultaRepository.ObterPorPacienteAsync(pacienteId);
            var evolucoes = await _evolucaoRepository.ObterPorPacienteAsync(pacienteId, psicologoId);

            return new PacienteDetalhe(paciente, consultas.ToList(), evolucoes.ToList());
        }
    }

    public record AtualizarCondicoesPacienteRequest(TipoAtendimento Tipo, decimal ValorSessao, int DuracaoMinutos, bool Ativo);

    public class AtualizarCondicoesPacienteUseCase
    {
        private readonly IPacienteRepository _pacienteRepository;
        private readonly IConsultaRepository _consultaRepository;
        private readonly PsicologoAtual _psicologoAtual;

        public AtualizarCondicoesPacienteUseCase(
            IPacienteRepository pacienteRepository,
            IConsultaRepository consultaRepository,
            PsicologoAtual psicologoAtual)
        {
            _pacienteRepository = pacienteRepository;
            _consultaRepository = consultaRepository;
            _psicologoAtual = psicologoAtual;
        }

        // Retorna false se o paciente não existir
        public async Task<bool> ExecutarAsync(Guid pacienteId, AtualizarCondicoesPacienteRequest request, string adminEmail)
        {
            var paciente = await _pacienteRepository.ObterPorIdAsync(pacienteId);
            if (paciente == null)
                return false;

            var duracoesPermitidas = (await _psicologoAtual.ObterAsync()).DuracoesPermitidas;
            if (!duracoesPermitidas.Contains(request.DuracaoMinutos))
                throw new DomainValidationException($"Duração inválida. Opções: {string.Join(", ", duracoesPermitidas)} minutos.");

            paciente.DefinirCondicoesAtendimento(request.Tipo, request.ValorSessao, request.DuracaoMinutos, adminEmail);

            var desativando = paciente.Ativo && !request.Ativo;
            if (desativando)
                paciente.Desativar(adminEmail);
            else if (!paciente.Ativo && request.Ativo)
                paciente.Reativar(adminEmail);

            await _pacienteRepository.AtualizarAsync(paciente);

            // Pendentes deixam de valer; consultas pagas ficam para o psicólogo decidir (exigem estorno)
            if (desativando)
                await _consultaRepository.CancelarPendentesDoPacienteAsync(pacienteId);

            return true;
        }
    }

    public record ResultadoExclusaoPaciente(bool Encontrado, int PendentesCanceladas);

    public class ExcluirPacienteUseCase
    {
        private readonly IPacienteRepository _pacienteRepository;
        private readonly IConsultaRepository _consultaRepository;

        public ExcluirPacienteUseCase(IPacienteRepository pacienteRepository, IConsultaRepository consultaRepository)
        {
            _pacienteRepository = pacienteRepository;
            _consultaRepository = consultaRepository;
        }

        public async Task<ResultadoExclusaoPaciente> ExecutarAsync(Guid pacienteId, string adminEmail)
        {
            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);
            if (paciente == null)
                return new ResultadoExclusaoPaciente(false, 0);

            if (paciente.EstaExcluido)
                throw new DomainValidationException("Este paciente já está excluído.");

            var agora = DateTime.UtcNow;
            if (await _consultaRepository.ExisteConsultaPagaFuturaDoPacienteAsync(pacienteId, agora))
                throw new DomainValidationException(
                    "Não é possível excluir um paciente com consultas pagas ou confirmadas futuras. Cancele ou resolva essas sessões antes de excluir.");

            paciente.Excluir(adminEmail, agora);
            // Entidade paciente já está rastreada: CancelarPendentesDoPacienteAsync chama SaveChangesAsync,
            // persistindo a exclusão lógica e o cancelamento das reservas Pendente na mesma transação atômica.
            var pendentesCanceladas = await _consultaRepository.CancelarPendentesDoPacienteAsync(pacienteId);
            return new ResultadoExclusaoPaciente(true, pendentesCanceladas);
        }
    }

    public class RestaurarPacienteUseCase
    {
        private readonly IPacienteRepository _pacienteRepository;

        public RestaurarPacienteUseCase(IPacienteRepository pacienteRepository)
        {
            _pacienteRepository = pacienteRepository;
        }

        public async Task<bool> ExecutarAsync(Guid pacienteId, string adminEmail)
        {
            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);
            if (paciente == null)
                return false;

            paciente.Restaurar(adminEmail);
            await _pacienteRepository.AtualizarAsync(paciente);
            return true;
        }
    }
}
