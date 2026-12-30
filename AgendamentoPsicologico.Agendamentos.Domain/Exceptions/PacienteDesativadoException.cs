namespace AgendamentoPsicologico.Agendamentos.Domain.Exceptions
{
    public class PacienteDesativadoException : DomainValidationException
    {
        public PacienteDesativadoException(string? mensagem = null)
            : base(mensagem ?? "Seu cadastro está desativado. Entre em contato com o consultório para agendar.")
        {
        }
    }
}
