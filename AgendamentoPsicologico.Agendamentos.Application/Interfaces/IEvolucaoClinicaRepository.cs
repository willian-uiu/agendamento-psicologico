using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    public interface IEvolucaoClinicaRepository
    {
        Task SalvarAsync(EvolucaoClinica evolucao);
        Task<IEnumerable<EvolucaoClinica>> ObterPorPacienteAsync(Guid pacienteId, Guid psicologoId);
    }
}
