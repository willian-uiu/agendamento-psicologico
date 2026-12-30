namespace AgendamentoPsicologico.Agendamentos.Domain.Exceptions
{
    public class HorarioIndisponivelException : DomainValidationException
    {
        public HorarioIndisponivelException() : base("Este horário já está reservado.")
        {
        }
    }
}
