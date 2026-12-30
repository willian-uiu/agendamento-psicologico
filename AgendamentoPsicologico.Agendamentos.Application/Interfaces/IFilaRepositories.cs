using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    // Adicionar* não salva: a gravação acontece no IUnitOfWork, junto com a consulta
    public interface ITarefaRepository
    {
        void Adicionar(Tarefa tarefa);
        Task<IReadOnlyList<Tarefa>> ObterProntasAsync(DateTime agoraUtc, int limite);
    }

    public record PendenciaComConsulta(Pendencia Pendencia, Consulta? Consulta);

    public interface IPendenciaRepository
    {
        void Adicionar(Pendencia pendencia);
        Task<Pendencia?> ObterPorIdAsync(Guid id);
        Task<bool> ExisteAbertaAsync(Guid consultaId, TipoPendencia tipo);
        Task<IReadOnlyList<PendenciaComConsulta>> ListarAsync(bool abertas, int limite);
        Task<int> ContarAbertasAsync();
    }
}
