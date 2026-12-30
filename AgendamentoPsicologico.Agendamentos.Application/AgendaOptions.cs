using System;
using System.Collections.Generic;

namespace AgendamentoPsicologico.Agendamentos.Application
{
    // Seção "Agenda" do appsettings.
    // Fixos: PsicologoId, TimeZone e IntervaloInicioMinutos.
    // Os demais são só valores iniciais: criam o Psicologo no banco na primeira execução;
    // depois disso o psicólogo os edita pelo painel e o banco é a fonte da verdade.
    public class AgendaOptions
    {
        public Guid PsicologoId { get; set; }
        public string TimeZone { get; set; } = "America/Sao_Paulo";

        // Intervalo entre os inícios de horário oferecidos dentro de cada janela
        public int IntervaloInicioMinutos { get; set; } = 60;

        // --- Valores iniciais (seed) ---
        public string PsicologoEmail { get; set; } = string.Empty;
        public decimal ValorSessaoPadrao { get; set; } = 150m;
        public decimal ValorSessaoSocialPadrao { get; set; } = 60m;
        public int DuracaoPadraoMinutos { get; set; } = 50;

        // Sem valores iniciais: o binder de configuração acrescentaria aos defaults em vez de substituir
        public List<int> DuracoesPermitidas { get; set; } = new();

        // Chaves: Domingo, Segunda, Terca, Quarta, Quinta, Sexta, Sabado. Dia ausente ou lista vazia = fechado.
        public Dictionary<string, List<JanelaAtendimento>> Expediente { get; set; } = new();

        private static readonly string[] NomesDias = { "Domingo", "Segunda", "Terca", "Quarta", "Quinta", "Sexta", "Sabado" };

        public TimeZoneInfo ObterFusoHorario() => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

        public IEnumerable<(DayOfWeek Dia, TimeSpan Inicio, TimeSpan Fim)> JanelasIniciais()
        {
            foreach (var (chave, janelas) in Expediente)
            {
                var indice = Array.IndexOf(NomesDias, chave);
                if (indice < 0)
                    throw new InvalidOperationException($"Dia inválido em 'Agenda:Expediente': '{chave}'. Use: {string.Join(", ", NomesDias)}.");
                foreach (var j in janelas)
                    yield return ((DayOfWeek)indice, j.Inicio, j.Fim);
            }
        }

        public void Validar()
        {
            if (PsicologoId == Guid.Empty)
                throw new InvalidOperationException("Configure 'Agenda:PsicologoId'.");

            ObterFusoHorario(); // Lança se o fuso configurado não existir

            if (IntervaloInicioMinutos <= 0)
                throw new InvalidOperationException("'Agenda:IntervaloInicioMinutos' deve ser maior que zero.");

            if (DuracoesPermitidas.Count == 0)
                DuracoesPermitidas = new List<int> { 30, 50, 60, 90, 120 };
        }
    }

    public class JanelaAtendimento
    {
        public TimeSpan Inicio { get; set; }
        public TimeSpan Fim { get; set; }
    }
}
