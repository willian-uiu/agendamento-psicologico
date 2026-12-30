using System;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Domain.Entities
{
    public enum TipoPendencia
    {
        PagaSemHorario = 1,
        FalhaAgendaGoogle = 2,
        FalhaEmailPaciente = 3,
        ConsultaCanceladaPaga = 4
    }

    // Problema que exige ação do psicólogo; aparece no painel e gera e-mail para ele
    public class Pendencia
    {
        public Guid Id { get; private set; }
        public TipoPendencia Tipo { get; private set; }
        public Guid ConsultaId { get; private set; }
        public string Descricao { get; private set; } = string.Empty;
        public DateTime CriadaEm { get; private set; }
        public DateTime? ResolvidaEm { get; private set; }
        public string? ResolvidaPor { get; private set; }
        public string? Observacao { get; private set; }

        public bool Aberta => ResolvidaEm == null;

        protected Pendencia() { } // EF Core

        public Pendencia(TipoPendencia tipo, Guid consultaId, string descricao)
        {
            Id = Guid.NewGuid();
            Tipo = tipo;
            ConsultaId = consultaId;
            Descricao = descricao;
            CriadaEm = DateTime.UtcNow;
        }

        public void Resolver(string resolvidaPor, string? observacao)
        {
            if (!Aberta)
                throw new DomainValidationException("Esta pendência já foi resolvida.");
            if (observacao?.Length > 500)
                throw new DomainValidationException("A observação deve ter no máximo 500 caracteres.");

            ResolvidaEm = DateTime.UtcNow;
            ResolvidaPor = resolvidaPor;
            Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        }
    }
}
