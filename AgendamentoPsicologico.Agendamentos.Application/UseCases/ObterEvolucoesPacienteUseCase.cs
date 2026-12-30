using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class ObterEvolucoesPacienteUseCase
    {
        private readonly IEvolucaoClinicaRepository _evolucaoRepository;

        public ObterEvolucoesPacienteUseCase(IEvolucaoClinicaRepository evolucaoRepository)
        {
            _evolucaoRepository = evolucaoRepository;
        }

        public async Task<IEnumerable<EvolucaoClinica>> ExecutarAsync(Guid pacienteId, Guid psicologoId)
        {
            return await _evolucaoRepository.ObterPorPacienteAsync(pacienteId, psicologoId);
        }
    }
}
