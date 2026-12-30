using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories
{
    public class EvolucaoClinicaRepository : IEvolucaoClinicaRepository
    {
        private readonly ApplicationDbContext _context;

        public EvolucaoClinicaRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task SalvarAsync(EvolucaoClinica evolucao)
        {
            await _context.EvolucoesClinicas.AddAsync(evolucao);
            await _context.SaveChangesAsync();
        }

        public async Task<IEnumerable<EvolucaoClinica>> ObterPorPacienteAsync(Guid pacienteId, Guid psicologoId)
        {
            return await _context.EvolucoesClinicas
                .Where(e => e.PacienteId == pacienteId && e.PsicologoId == psicologoId)
                .OrderByDescending(e => e.DataRegistro)
                .ToListAsync();
        }
    }
}
