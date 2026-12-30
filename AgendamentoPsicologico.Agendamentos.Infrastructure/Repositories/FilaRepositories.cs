using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories
{
    public class TarefaRepository : ITarefaRepository
    {
        private readonly ApplicationDbContext _context;

        public TarefaRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public void Adicionar(Tarefa tarefa) => _context.Tarefas.Add(tarefa);

        public async Task<IReadOnlyList<Tarefa>> ObterProntasAsync(DateTime agoraUtc, int limite)
        {
            return await _context.Tarefas
                .Where(t => t.Status == StatusTarefa.Pendente && t.ProximaTentativaEm <= agoraUtc)
                .OrderBy(t => t.ProximaTentativaEm)
                .Take(limite)
                .ToListAsync();
        }
    }

    public class PendenciaRepository : IPendenciaRepository
    {
        private readonly ApplicationDbContext _context;

        public PendenciaRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public void Adicionar(Pendencia pendencia) => _context.Pendencias.Add(pendencia);

        public async Task<Pendencia?> ObterPorIdAsync(Guid id) =>
            await _context.Pendencias.FirstOrDefaultAsync(p => p.Id == id);

        public async Task<bool> ExisteAbertaAsync(Guid consultaId, TipoPendencia tipo) =>
            await _context.Pendencias.AnyAsync(p => p.ConsultaId == consultaId && p.Tipo == tipo && p.ResolvidaEm == null);

        public async Task<IReadOnlyList<PendenciaComConsulta>> ListarAsync(bool abertas, int limite)
        {
            var query = _context.Pendencias.AsNoTracking()
                .Where(p => abertas ? p.ResolvidaEm == null : p.ResolvidaEm != null);

            query = abertas ? query.OrderBy(p => p.CriadaEm) : query.OrderByDescending(p => p.ResolvidaEm);

            var pendencias = await query.Take(limite).ToListAsync();
            var ids = pendencias.Select(p => p.ConsultaId).Distinct().ToList();
            var consultas = await _context.Consultas.AsNoTracking()
                .Where(c => ids.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id);

            return pendencias
                .Select(p => new PendenciaComConsulta(p, consultas.GetValueOrDefault(p.ConsultaId)))
                .ToList();
        }

        public async Task<int> ContarAbertasAsync() =>
            await _context.Pendencias.CountAsync(p => p.ResolvidaEm == null);
    }
}
