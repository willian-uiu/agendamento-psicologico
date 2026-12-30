using System.Collections.Generic;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Application.ReadModels
{
    public record PacienteDetalhe(
        Paciente Paciente,
        IReadOnlyList<Consulta> Consultas,
        IReadOnlyList<EvolucaoClinica> Evolucoes);
}
