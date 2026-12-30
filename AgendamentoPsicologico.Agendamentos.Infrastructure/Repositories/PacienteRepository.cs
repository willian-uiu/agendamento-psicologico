using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.ReadModels;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories
{
    public class PacienteRepository : IPacienteRepository
    {
        private readonly ApplicationDbContext _context;

        public PacienteRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Paciente> ObterPorIdAsync(Guid id)
        {
            return await _context.Pacientes.FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<Paciente?> ObterPorIdIncluindoExcluidosAsync(Guid id)
        {
            return await _context.Pacientes
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<Dictionary<Guid, Paciente>> ObterPorIdsAsync(IEnumerable<Guid> ids)
        {
            var lista = ids.Distinct().ToList();
            if (lista.Count == 0)
                return new Dictionary<Guid, Paciente>();

            return await _context.Pacientes
                .AsNoTracking()
                .Where(p => lista.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id);
        }

        public async Task<Dictionary<Guid, Paciente>> ObterPorIdsIncluindoExcluidosAsync(IEnumerable<Guid> ids)
        {
            var lista = ids.Distinct().ToList();
            if (lista.Count == 0)
                return new Dictionary<Guid, Paciente>();

            return await _context.Pacientes
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => lista.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id);
        }

        public async Task AdicionarAsync(Paciente paciente)
        {
            await _context.Pacientes.AddAsync(paciente);
            await _context.SaveChangesAsync();
        }

        public async Task AtualizarAsync(Paciente paciente)
        {
            _context.Pacientes.Update(paciente);
            await _context.SaveChangesAsync();
        }

        public async Task<PaginaResultado<PacienteResumo>> ListarAsync(FiltroPacientes filtro)
        {
            var query = filtro.Status == FiltroStatusPaciente.Excluidos
                ? _context.Pacientes.IgnoreQueryFilters().AsNoTracking().Where(p => p.ExcluidoEm != null)
                : _context.Pacientes.AsNoTracking();

            if (filtro.Busca is { } busca)
            {
                // Escapa curingas do LIKE para a busca ser literal
                var padrao = "%" + busca.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                query = query.Where(p => EF.Functions.ILike(p.Nome, padrao) || EF.Functions.ILike(p.Email, padrao));
            }

            if (filtro.Tipo is { } tipo)
                query = query.Where(p => p.TipoAtendimento == tipo);

            query = filtro.Status switch
            {
                FiltroStatusPaciente.Ativos => query.Where(p => p.Ativo),
                FiltroStatusPaciente.Desativados => query.Where(p => !p.Ativo),
                _ => query
            };

            var total = await query.CountAsync();
            var agora = DateTime.UtcNow;

            var itens = await query
                .OrderBy(p => p.Nome)
                .Skip((filtro.Pagina - 1) * filtro.TamanhoPagina)
                .Take(filtro.TamanhoPagina)
                .Select(p => new PacienteResumo(
                    p.Id,
                    p.Nome,
                    p.Email,
                    p.TipoAtendimento,
                    p.ValorSessao,
                    p.DuracaoMinutos,
                    p.Ativo,
                    _context.Consultas
                        .Where(c => c.PacienteId == p.Id && c.Status == StatusConsulta.Confirmada && c.DataHora <= agora)
                        .Max(c => (DateTime?)c.DataHora),
                    p.ExcluidoEm))
                .ToListAsync();

            return new PaginaResultado<PacienteResumo>(itens, total, filtro.Pagina, filtro.TamanhoPagina);
        }

        public async Task<Dictionary<int, int>> ContarPorDuracaoAsync()
        {
            return await _context.Pacientes
                .GroupBy(p => p.DuracaoMinutos)
                .Select(g => new { Duracao = g.Key, Quantidade = g.Count() })
                .ToDictionaryAsync(x => x.Duracao, x => x.Quantidade);
        }
    }
}
