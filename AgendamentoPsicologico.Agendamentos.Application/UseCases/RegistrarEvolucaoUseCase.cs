using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class RegistrarEvolucaoRequest
    {
        public Guid PacienteId { get; set; }
        public string Notas { get; set; } = string.Empty;
    }

    public class RegistrarEvolucaoUseCase
    {
        private readonly IEvolucaoClinicaRepository _evolucaoRepository;
        private readonly IPacienteRepository _pacienteRepository;

        public RegistrarEvolucaoUseCase(IEvolucaoClinicaRepository evolucaoRepository, IPacienteRepository pacienteRepository)
        {
            _evolucaoRepository = evolucaoRepository;
            _pacienteRepository = pacienteRepository;
        }

        public async Task<EvolucaoClinica> ExecutarAsync(Guid psicologoId, RegistrarEvolucaoRequest request)
        {
            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(request.PacienteId);
            if (paciente == null)
                throw new DomainValidationException("Paciente não encontrado.");
            if (paciente.EstaExcluido)
                throw new DomainValidationException("Não é possível registrar evolução clínica para um paciente excluído. Restaure o cadastro antes.");

            var evolucao = new EvolucaoClinica(request.PacienteId, psicologoId, request.Notas);
            await _evolucaoRepository.SalvarAsync(evolucao);
            return evolucao;
        }
    }
}
