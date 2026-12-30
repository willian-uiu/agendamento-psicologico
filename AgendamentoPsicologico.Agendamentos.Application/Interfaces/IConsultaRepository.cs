using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    public interface IConsultaRepository
    {
        // True se alguma consulta ativa do psicólogo se sobrepõe ao intervalo [inicio, fim)
        Task<bool> ExisteConsultaNoHorarioAsync(Guid psicologoId, DateTime inicio, DateTime fim, Guid? consultaIdIgnorar = null);
        Task SalvarAsync(Consulta consulta);
        Task SalvarVariasAsync(IEnumerable<Consulta> consultas);

        // Novo método adicionado
        Task<Consulta> ObterPorIdAsync(Guid id);
        Task<IReadOnlyList<Consulta>> ObterPorPacoteIdAsync(Guid pacoteId);
        Task AtualizarAsync(Consulta consulta);

        Task<IEnumerable<Consulta>> ObterPorPsicologoEPeriodoAsync(Guid psicologoId, DateTime inicio, DateTime fim);
        Task<IEnumerable<Consulta>> ObterRecentesPorPsicologoAsync(Guid psicologoId);
        Task<IEnumerable<Consulta>> ObterPorPacienteAsync(Guid pacienteId);

        // Cancela pendentes cujo prazo de pagamento venceu; retorna quantas foram expiradas
        Task<int> ExpirarPendentesVencidasAsync(DateTime agoraUtc);

        // Usado ao desativar/excluir paciente; consultas pagas são mantidas
        Task<int> CancelarPendentesDoPacienteAsync(Guid pacienteId);

        // Impede soft delete enquanto houver sessões pagas/confirmadas futuras sem tratamento
        Task<bool> ExisteConsultaPagaFuturaDoPacienteAsync(Guid pacienteId, DateTime agoraUtc);

        // Prevenção de bloqueio abusivo da agenda (slot hoarding): conta reservas pendentes ativas do paciente
        Task<int> ContarPendentesAtivasDoPacienteAsync(Guid pacienteId, DateTime agoraUtc);

        // Lista reservas pendentes ativas do psicólogo para atalho no painel admin
        Task<IReadOnlyList<Consulta>> ObterPendentesAtivasPorPsicologoAsync(Guid psicologoId, DateTime agoraUtc);
    }
}
