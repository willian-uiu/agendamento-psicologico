using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    public interface IAgendaPsicologoService
    {
        // Retorna os inícios (UTC) em que uma sessão da duração informada cabe no expediente e está livre no Google.
        // Em reagendamentos, 'intervaloIgnorar' desconsidera o bloco ocupado pelo evento antigo da própria consulta.
        Task<IEnumerable<DateTime>> ObterHorariosDisponiveisAsync(
            Guid psicologoId,
            DateTime inicio,
            DateTime fim,
            int duracaoMinutos,
            (DateTime Inicio, DateTime Fim)? intervaloIgnorar = null);

        // Eventos da agenda do psicólogo no intervalo (painel "Agenda de Hoje"), via conta de serviço
        Task<IReadOnlyList<EventoAgenda>> ObterEventosAsync(DateTime inicioUtc, DateTime fimUtc);
    }

    public record EventoAgenda(string Id, string Titulo, DateTime? Inicio, DateTime? Fim, bool DiaInteiro, string? LinkVideochamada);
}
