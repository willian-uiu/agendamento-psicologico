using System;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Domain.Entities
{
    public class EvolucaoClinica
    {
        public Guid Id { get; private set; }
        public Guid PacienteId { get; private set; }
        public Guid PsicologoId { get; private set; }
        public string Notas { get; private set; }
        public DateTime DataRegistro { get; private set; }

        protected EvolucaoClinica() { } // EF Core

        public EvolucaoClinica(Guid pacienteId, Guid psicologoId, string notas)
        {
            if (pacienteId == Guid.Empty) throw new DomainValidationException("Paciente inválido.");
            if (psicologoId == Guid.Empty) throw new DomainValidationException("Psicólogo inválido.");
            if (string.IsNullOrWhiteSpace(notas)) throw new DomainValidationException("As notas clínicas não podem ser vazias.");

            Id = Guid.NewGuid();
            PacienteId = pacienteId;
            PsicologoId = psicologoId;
            Notas = notas;
            DataRegistro = DateTime.UtcNow;
        }

        public void AtualizarNotas(string novasNotas)
        {
            if (string.IsNullOrWhiteSpace(novasNotas)) throw new DomainValidationException("As notas clínicas não podem ser vazias.");
            Notas = novasNotas;
        }
    }
}
