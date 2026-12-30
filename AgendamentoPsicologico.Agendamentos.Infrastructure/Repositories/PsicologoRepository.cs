using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories
{
    public class PsicologoRepository : IPsicologoRepository
    {
        private readonly ApplicationDbContext _context;

        public PsicologoRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Psicologo?> ObterPorIdAsync(Guid id)
        {
            return await _context.Psicologos.FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task AdicionarAsync(Psicologo psicologo)
        {
            await _context.Psicologos.AddAsync(psicologo);
            await _context.SaveChangesAsync();
        }

        public async Task AtualizarAsync(Psicologo psicologo)
        {
            // A entidade já vem rastreada do ObterPorIdAsync; Update() marcaria as janelas
            // substituídas como modificadas em vez de removidas/adicionadas
            await _context.SaveChangesAsync();
        }
    }
}
