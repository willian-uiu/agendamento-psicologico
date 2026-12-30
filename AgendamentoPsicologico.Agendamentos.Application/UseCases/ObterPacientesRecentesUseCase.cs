using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class PacienteRecenteDto
    {
        public Guid PacienteId { get; set; }
        public string Nome { get; set; }
        public DateTime UltimaSessao { get; set; }
        public string Status { get; set; } // Ativo ou Inativo
    }

    public class ObterPacientesRecentesUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly IPacienteRepository _pacienteRepository;

        public ObterPacientesRecentesUseCase(IConsultaRepository consultaRepository, IPacienteRepository pacienteRepository)
        {
            _consultaRepository = consultaRepository;
            _pacienteRepository = pacienteRepository;
        }

        public async Task<IEnumerable<PacienteRecenteDto>> ExecutarAsync(Guid psicologoId)
        {
            var consultas = (await _consultaRepository.ObterRecentesPorPsicologoAsync(psicologoId)).ToList();
            if (consultas.Count == 0)
                return Array.Empty<PacienteRecenteDto>();

            // ObterPorIdsAsync respeita o Global Query Filter (exclui automaticamente pacientes com soft delete)
            var pacientesVisiveis = await _pacienteRepository.ObterPorIdsAsync(consultas.Select(c => c.PacienteId));

            var pacientesAgrupados = consultas
                .Where(c => pacientesVisiveis.ContainsKey(c.PacienteId))
                .GroupBy(c => c.PacienteId)
                .Select(g =>
                {
                    var paciente = pacientesVisiveis[g.Key];
                    return new PacienteRecenteDto
                    {
                        PacienteId = g.Key,
                        Nome = !string.IsNullOrWhiteSpace(paciente.Nome) ? paciente.Nome : g.First().NomePaciente,
                        UltimaSessao = g.Max(c => c.DataHora),
                        Status = paciente.Ativo ? "Ativo" : "Desativado"
                    };
                })
                .OrderByDescending(p => p.UltimaSessao)
                .Take(10)
                .ToList();

            return pacientesAgrupados;
        }
    }
}
