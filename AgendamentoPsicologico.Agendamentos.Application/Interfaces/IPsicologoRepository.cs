using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    public interface IPsicologoRepository
    {
        Task<Psicologo?> ObterPorIdAsync(Guid id);
        Task AdicionarAsync(Psicologo psicologo);
        Task AtualizarAsync(Psicologo psicologo);
    }
}
