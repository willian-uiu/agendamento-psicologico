using System;

namespace AgendamentoPsicologico.Agendamentos.Domain.Entities
{
    public enum TipoTarefa
    {
        CriarEventoAgenda = 1,
        EnviarEmailConfirmacao = 2,
        EnviarEmailPagamentoSemHorario = 3,
        AvisarPsicologoPendencia = 4,
        RemoverEventoAgenda = 5,
        EnviarEmailCancelamento = 6,
        AtualizarEventoAgenda = 7,
        EnviarEmailReagendamento = 8,
        AvisarPsicologoReagendamento = 9
    }

    public enum StatusTarefa
    {
        Pendente = 1,
        Concluida = 2,
        Falhou = 3
    }

    // Fila (outbox) de efeitos externos: gravada na mesma transação da mudança da consulta
    // e executada em segundo plano, com novas tentativas
    public class Tarefa
    {
        // Espera antes de cada nova tentativa (minutos): 1 + 2 + 5 + 10 + 15 ≈ 33 min no total
        private static readonly int[] EsperaMinutos = { 1, 2, 5, 10, 15 };
        public static int MaximoTentativas => EsperaMinutos.Length;

        public Guid Id { get; private set; }
        public TipoTarefa Tipo { get; private set; }
        public Guid ConsultaId { get; private set; }
        public Guid? PendenciaId { get; private set; }
        public StatusTarefa Status { get; private set; }
        public int Tentativas { get; private set; }
        public DateTime ProximaTentativaEm { get; private set; }
        public string? UltimoErro { get; private set; }
        public DateTime CriadaEm { get; private set; }
        public DateTime? ConcluidaEm { get; private set; }

        protected Tarefa() { } // EF Core

        public Tarefa(TipoTarefa tipo, Guid consultaId, Guid? pendenciaId = null)
        {
            Id = Guid.NewGuid();
            Tipo = tipo;
            ConsultaId = consultaId;
            PendenciaId = pendenciaId;
            Status = StatusTarefa.Pendente;
            CriadaEm = DateTime.UtcNow;
            ProximaTentativaEm = CriadaEm;
        }

        public void Concluir()
        {
            Status = StatusTarefa.Concluida;
            ConcluidaEm = DateTime.UtcNow;
            UltimoErro = null;
        }

        // Retorna true quando esgotou as tentativas
        public bool RegistrarFalha(string erro)
        {
            UltimoErro = erro.Length > 1000 ? erro[..1000] : erro;
            Tentativas++;

            if (Tentativas >= MaximoTentativas)
            {
                Status = StatusTarefa.Falhou;
                return true;
            }

            ProximaTentativaEm = DateTime.UtcNow.AddMinutes(EsperaMinutos[Tentativas - 1]);
            return false;
        }
    }
}
