using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories
{
    public class ConsultaRepository : IConsultaRepository
    {
        private readonly ApplicationDbContext _context;

        public async Task<IEnumerable<Consulta>> ObterPorPsicologoEPeriodoAsync(Guid psicologoId, DateTime inicio, DateTime fim)
        {
            return await _context.Consultas
                .Where(c => c.PsicologoId == psicologoId && c.DataHora >= inicio && c.DataHora <= fim)
                .ToListAsync();
        }

        public async Task<IEnumerable<Consulta>> ObterRecentesPorPsicologoAsync(Guid psicologoId)
        {
            return await _context.Consultas
                .Where(c => c.PsicologoId == psicologoId)
                .OrderByDescending(c => c.DataHora)
                .ToListAsync();
        }

        public ConsultaRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> ExisteConsultaNoHorarioAsync(Guid psicologoId, DateTime inicio, DateTime fim, Guid? consultaIdIgnorar = null)
        {
            var agora = DateTime.UtcNow;
            return await _context.Consultas
                .AnyAsync(c => c.PsicologoId == psicologoId
                    && (!consultaIdIgnorar.HasValue || c.Id != consultaIdIgnorar.Value)
                    && c.DataHora < fim && c.DataFim > inicio
                    && c.Status != StatusConsulta.Cancelada && c.Status != StatusConsulta.AguardandoRemarcacao
                    && !(c.Status == StatusConsulta.Pendente && c.ExpiraEm <= agora));
        }

        public async Task SalvarAsync(Consulta consulta)
        {
            await _context.Consultas.AddAsync(consulta);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.UniqueViolation
            })
            {
                _context.Entry(consulta).State = EntityState.Detached;
                throw new HorarioIndisponivelException();
            }
        }

        public async Task SalvarVariasAsync(IEnumerable<Consulta> consultas)
        {
            var lista = consultas.ToList();
            await _context.Consultas.AddRangeAsync(lista);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.UniqueViolation
            })
            {
                foreach (var consulta in lista)
                    _context.Entry(consulta).State = EntityState.Detached;
                throw new HorarioIndisponivelException();
            }
        }

        public async Task<int> ExpirarPendentesVencidasAsync(DateTime agoraUtc)
        {
            var vencidas = await _context.Consultas
                .Where(c => c.Status == StatusConsulta.Pendente && c.ExpiraEm <= agoraUtc)
                .ToListAsync();

            foreach (var consulta in vencidas)
                consulta.Expirar();

            await _context.SaveChangesAsync();
            return vencidas.Count;
        }

        public async Task<IEnumerable<Consulta>> ObterPorPacienteAsync(Guid pacienteId)
        {
            return await _context.Consultas
                .Where(c => c.PacienteId == pacienteId)
                .OrderByDescending(c => c.DataHora)
                .ToListAsync();
        }

        public async Task<int> CancelarPendentesDoPacienteAsync(Guid pacienteId)
        {
            var pendentes = await _context.Consultas
                .Where(c => c.PacienteId == pacienteId && c.Status == StatusConsulta.Pendente)
                .ToListAsync();

            foreach (var consulta in pendentes)
                consulta.CancelarPendente();

            await _context.SaveChangesAsync();
            return pendentes.Count;
        }

        public async Task<bool> ExisteConsultaPagaFuturaDoPacienteAsync(Guid pacienteId, DateTime agoraUtc)
        {
            return await _context.Consultas.AnyAsync(c =>
                c.PacienteId == pacienteId
                && c.DataHora > agoraUtc
                && (c.Status == StatusConsulta.Confirmada
                    || c.Status == StatusConsulta.Paga
                    || c.Status == StatusConsulta.AguardandoRemarcacao));
        }

        public async Task<int> ContarPendentesAtivasDoPacienteAsync(Guid pacienteId, DateTime agoraUtc)
        {
            // Conta checkouts pendentes distintos (um pacote com N sessões conta como 1 reserva pendente)
            return await _context.Consultas
                .Where(c => c.PacienteId == pacienteId
                    && c.Status == StatusConsulta.Pendente
                    && c.ExpiraEm > agoraUtc)
                .Select(c => c.PacoteId ?? c.Id)
                .Distinct()
                .CountAsync();
        }

        public async Task<IReadOnlyList<Consulta>> ObterPendentesAtivasPorPsicologoAsync(Guid psicologoId, DateTime agoraUtc)
        {
            return await _context.Consultas
                .Where(c => c.PsicologoId == psicologoId
                    && c.Status == StatusConsulta.Pendente
                    && c.ExpiraEm > agoraUtc)
                .OrderBy(c => c.ExpiraEm)
                .ToListAsync();
        }

        public async Task<Consulta> ObterPorIdAsync(Guid id)
        {
            // O FindAsync procura pela chave primária mapeada
            return await _context.Consultas.FindAsync(id);
        }

        public async Task<IReadOnlyList<Consulta>> ObterPorPacoteIdAsync(Guid pacoteId)
        {
            return await _context.Consultas
                .Where(c => c.PacoteId == pacoteId)
                .OrderBy(c => c.DataHora)
                .ToListAsync();
        }

        public async Task AtualizarAsync(Consulta consulta)
        {
            _context.Consultas.Update(consulta);
            await _context.SaveChangesAsync();
        }
    }
}