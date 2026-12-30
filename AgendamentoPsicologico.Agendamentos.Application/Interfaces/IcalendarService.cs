using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    public interface ICalendarService
    {
        // Idempotente: repetir para a mesma consulta não cria evento duplicado (a fila pode reexecutar)
        Task CriarEventoAsync(Consulta consulta);
        // Atualiza o horário de um evento existente (Events.Patch) com fallback para criação em 404
        Task AtualizarEventoAsync(Consulta consulta);
        // Idempotente: ignora 404/410 se o evento já foi removido ou não chegou a ser criado
        Task RemoverEventoAsync(Consulta consulta);
    }
}
