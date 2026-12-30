using System;

namespace AgendamentoPsicologico.Agendamentos.Domain.Exceptions
{
    // Outro processo alterou o mesmo registro ao mesmo tempo (ex.: dois webhooks do mesmo pagamento)
    public class ConflitoConcorrenciaException : Exception
    {
        public ConflitoConcorrenciaException() : base("O registro foi alterado por outra operação simultânea.")
        {
        }
    }
}
