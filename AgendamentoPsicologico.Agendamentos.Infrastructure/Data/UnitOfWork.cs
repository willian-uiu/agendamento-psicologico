using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Data
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly ApplicationDbContext _context;

        public UnitOfWork(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task SalvarAsync()
        {
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflitoConcorrenciaException();
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.UniqueViolation
            })
            {
                throw new HorarioIndisponivelException();
            }
        }

        public void DescartarAlteracoes() => _context.ChangeTracker.Clear();
    }
}
