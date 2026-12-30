namespace AgendamentoPsicologico.Agendamentos.Domain.Exceptions
{
    public class CadastroIncompletoException : DomainValidationException
    {
        public CadastroIncompletoException() : base("Complete seu cadastro antes de agendar uma consulta.")
        {
        }
    }
}
