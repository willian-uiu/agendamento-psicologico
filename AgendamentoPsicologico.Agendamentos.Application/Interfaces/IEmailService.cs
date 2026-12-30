using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    // Implementações devem lançar exceção quando o envio falhar: a fila de tarefas usa isso para tentar de novo
    public interface IEmailService
    {
        Task EnviarEmailConfirmacaoAsync(Consulta consulta);
        Task EnviarEmailReagendamentoAsync(Consulta consulta);
        Task EnviarEmailPagamentoSemHorarioAsync(Consulta consulta);
        Task EnviarEmailCancelamentoAsync(Consulta consulta, bool estavaPaga);
        Task EnviarAvisoPsicologoAsync(string destinatario, string assunto, string corpo);
    }
}
