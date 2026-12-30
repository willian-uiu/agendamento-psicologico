using System;

namespace AgendamentoPsicologico.Agendamentos.Domain.Exceptions
{
    public class DomainValidationException : Exception
    {
        public DomainValidationException(string message) : base(message)
        {
        }
    }
}