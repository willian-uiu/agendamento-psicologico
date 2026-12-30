using System.Threading.Tasks;

namespace AgendamentoPsicologico.Agendamentos.Application.Interfaces
{
    // Grava numa única transação tudo o que foi alterado/adicionado no escopo (consulta + tarefas + pendências).
    // Lança HorarioIndisponivelException em sobreposição e ConflitoConcorrenciaException em edição simultânea.
    public interface IUnitOfWork
    {
        Task SalvarAsync();

        // Esquece alterações não gravadas, para reler o estado atual do banco após um conflito
        void DescartarAlteracoes();
    }
}
