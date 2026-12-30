using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.ReadModels;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    public interface IPacienteRepository
    {
        Task<Paciente> ObterPorIdAsync(Guid id);
        // Ignora Global Query Filter: usado em detalhe/restauração, bloqueio de re-login (MD5(sub)) e auditoria
        Task<Paciente?> ObterPorIdIncluindoExcluidosAsync(Guid id);
        Task<Dictionary<Guid, Paciente>> ObterPorIdsAsync(IEnumerable<Guid> ids);
        // Ignora Global Query Filter: usado em Faturamento e exportações Receita Saúde (preserva nome/CPF fiscal)
        Task<Dictionary<Guid, Paciente>> ObterPorIdsIncluindoExcluidosAsync(IEnumerable<Guid> ids);
        Task AdicionarAsync(Paciente paciente);
        Task AtualizarAsync(Paciente paciente);
        Task<PaginaResultado<PacienteResumo>> ListarAsync(FiltroPacientes filtro);

        // Duração da sessão -> quantidade de pacientes que a usam (ignora excluídos via Query Filter)
        Task<Dictionary<int, int>> ContarPorDuracaoAsync();
    }
}
