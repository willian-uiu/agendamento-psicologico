using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Domain.Entities
{
    public class Psicologo
    {
        // Menu de durações que o psicólogo pode oferecer (minutos)
        public static readonly IReadOnlyList<int> DuracoesDisponiveis = new[] { 30, 40, 45, 50, 60, 90, 120 };
        public const int PassoHorarioMinutos = 30;
        public const int BioTamanhoMaximo = 600;
        public const int QuantidadeMinimaPacoteMin = 2;
        public const int QuantidadeMinimaPacoteMax = 12;
        public const decimal DescontoPacoteMaximo = 50m;
        public const int DuracaoMinimaDescontoPacote = 50;

        private static readonly Regex FormatoCrp = new(@"^\d{2}/\d{4,6}$", RegexOptions.Compiled);

        public Guid Id { get; private set; }

        // Login no painel (admin) e calendário Google consultado na disponibilidade. Não editáveis pelo painel.
        public string EmailLogin { get; private set; } = string.Empty;
        public string EmailAgenda { get; private set; } = string.Empty;

        // Perfil público
        public string NomeExibicao { get; private set; } = string.Empty;
        public string Crp { get; private set; } = string.Empty;
        public string Abordagem { get; private set; } = string.Empty;
        public string Bio { get; private set; } = string.Empty;
        public string Modalidade { get; private set; } = string.Empty;

        // Sessões e valores
        public decimal ValorSessaoPadrao { get; private set; }
        public decimal ValorSessaoSocialPadrao { get; private set; }
        public List<int> DuracoesPermitidas { get; private set; } = new();
        public int DuracaoPadraoMinutos { get; private set; }

        // Desconto progressivo simples por pacote (DescontoPacotePercentual == 0 desativa o desconto)
        public int QuantidadeMinimaPacote { get; private set; } = 4;
        public decimal DescontoPacotePercentual { get; private set; } = 0m;

        private readonly List<JanelaExpediente> _janelas = new();
        public IReadOnlyCollection<JanelaExpediente> Janelas => _janelas;

        private readonly List<PrecoDuracao> _precosDuracao = new();
        public IReadOnlyCollection<PrecoDuracao> PrecosDuracao => _precosDuracao;

        protected Psicologo() { } // EF Core

        public Psicologo(Guid id, string emailLogin, string emailAgenda)
        {
            if (id == Guid.Empty) throw new DomainValidationException("Psicólogo inválido.");
            Id = id;
            EmailLogin = emailLogin?.Trim() ?? string.Empty;
            EmailAgenda = emailAgenda?.Trim() ?? string.Empty;
        }

        // Só preenche se ainda vazio: trocar o login de um admin existente não é feito pela aplicação
        public void DefinirEmailLoginInicial(string email)
        {
            if (!string.IsNullOrWhiteSpace(EmailLogin))
                throw new DomainValidationException("O e-mail de login já está definido.");
            EmailLogin = email.Trim();
        }

        public void AtualizarPerfil(string nomeExibicao, string crp, string abordagem, string bio, string modalidade)
        {
            nomeExibicao = nomeExibicao?.Trim() ?? string.Empty;
            crp = crp?.Trim() ?? string.Empty;
            bio = bio?.Trim() ?? string.Empty;

            if (nomeExibicao.Length is < 3 or > 120)
                throw new DomainValidationException("O nome de exibição deve ter entre 3 e 120 caracteres.");
            if (!FormatoCrp.IsMatch(crp))
                throw new DomainValidationException("CRP inválido. Use o formato 00/000000 (região/número).");
            if (bio.Length > BioTamanhoMaximo)
                throw new DomainValidationException($"A bio deve ter no máximo {BioTamanhoMaximo} caracteres.");

            NomeExibicao = nomeExibicao;
            Crp = crp;
            Abordagem = Limitar(abordagem, 120);
            Bio = bio;
            Modalidade = Limitar(modalidade, 60);
        }

        public void DefinirSessoes(
            decimal valorPadrao,
            decimal valorSocial,
            IEnumerable<int> duracoes,
            int duracaoPadrao,
            int quantidadeMinimaPacote = 4,
            decimal descontoPacotePercentual = 0m,
            IEnumerable<PrecoDuracao>? precosDuracao = null)
        {
            var lista = duracoes.Distinct().OrderBy(d => d).ToList();
            if (lista.Count == 0)
                throw new DomainValidationException("Ofereça pelo menos uma duração de sessão.");
            if (lista.Any(d => !DuracoesDisponiveis.Contains(d)))
                throw new DomainValidationException($"Durações válidas: {string.Join(", ", DuracoesDisponiveis)} minutos.");
            if (!lista.Contains(duracaoPadrao))
                throw new DomainValidationException("A duração padrão precisa estar entre as durações oferecidas.");
            if (quantidadeMinimaPacote is < QuantidadeMinimaPacoteMin or > QuantidadeMinimaPacoteMax)
                throw new DomainValidationException($"A quantidade mínima do pacote deve estar entre {QuantidadeMinimaPacoteMin} e {QuantidadeMinimaPacoteMax} sessões.");
            if (descontoPacotePercentual < 0m || descontoPacotePercentual > DescontoPacoteMaximo)
                throw new DomainValidationException($"O desconto do pacote deve estar entre 0% e {DescontoPacoteMaximo:0.##}%.");
            if (decimal.Round(descontoPacotePercentual, 2) != descontoPacotePercentual)
                throw new DomainValidationException("O desconto do pacote deve ter no máximo 2 casas decimais.");

            var precosInformados = precosDuracao?.ToList();
            List<PrecoDuracao> tabelaFinal;

            if (precosInformados is { Count: > 0 })
            {
                if (precosInformados.Select(p => p.DuracaoMinutos).Distinct().Count() != precosInformados.Count)
                    throw new DomainValidationException("Não repita a mesma duração na tabela de valores.");

                var mapa = precosInformados.ToDictionary(p => p.DuracaoMinutos);
                if (lista.Any(d => !mapa.ContainsKey(d)) || mapa.Keys.Any(d => !lista.Contains(d)))
                    throw new DomainValidationException("Informe os valores padrão e social para todas as durações oferecidas.");

                foreach (var item in precosInformados)
                {
                    ValidarValor(item.ValorPadrao, $"padrão ({item.DuracaoMinutos} min)");
                    ValidarValor(item.ValorSocial, $"social ({item.DuracaoMinutos} min)");
                }

                tabelaFinal = lista.Select(d => mapa[d]).ToList();
                var precoPadrao = mapa[duracaoPadrao];
                valorPadrao = precoPadrao.ValorPadrao;
                valorSocial = precoPadrao.ValorSocial;
            }
            else
            {
                ValidarValor(valorPadrao, "padrão");
                ValidarValor(valorSocial, "social");
                tabelaFinal = lista.Select(d => new PrecoDuracao(d, valorPadrao, valorSocial)).ToList();
            }

            ValorSessaoPadrao = valorPadrao;
            ValorSessaoSocialPadrao = valorSocial;
            DuracoesPermitidas = lista;
            DuracaoPadraoMinutos = duracaoPadrao;
            QuantidadeMinimaPacote = quantidadeMinimaPacote;
            DescontoPacotePercentual = descontoPacotePercentual;

            _precosDuracao.Clear();
            _precosDuracao.AddRange(tabelaFinal);
        }

        public IReadOnlyList<PrecoDuracao> ObterTabelaPrecos()
        {
            var mapa = _precosDuracao.ToDictionary(p => p.DuracaoMinutos);
            return DuracoesPermitidas
                .OrderBy(d => d)
                .Select(d => mapa.TryGetValue(d, out var p)
                    ? p
                    : new PrecoDuracao(d, ValorSessaoPadrao, ValorSessaoSocialPadrao))
                .ToList();
        }

        public decimal ObterValorParaDuracao(Paciente paciente, int duracaoMinutos)
        {
            if (!DuracoesPermitidas.Contains(duracaoMinutos))
                throw new DomainValidationException("Duração de sessão não oferecida pelo psicólogo.");

            // Para a duração padrão do paciente, preserva o valor individual combinado no cadastro dele
            if (duracaoMinutos == paciente.DuracaoMinutos)
                return paciente.ValorSessao;

            var item = _precosDuracao.FirstOrDefault(p => p.DuracaoMinutos == duracaoMinutos);
            if (item != null)
                return paciente.TipoAtendimento == Enums.TipoAtendimento.Social ? item.ValorSocial : item.ValorPadrao;

            return ValorSugerido(paciente.TipoAtendimento);
        }

        public static bool DuracaoElegivelDescontoPacote(int duracaoMinutos) =>
            duracaoMinutos >= DuracaoMinimaDescontoPacote;

        public decimal CalcularDescontoPacote(int quantidadeSessoes, int duracaoMinutos = DuracaoMinimaDescontoPacote) =>
            duracaoMinutos >= DuracaoMinimaDescontoPacote
            && quantidadeSessoes >= QuantidadeMinimaPacote
            && DescontoPacotePercentual > 0m
                ? DescontoPacotePercentual
                : 0m;

        public decimal CalcularValorUnitarioPacote(decimal valorSessao, int quantidadeSessoes, int duracaoMinutos = DuracaoMinimaDescontoPacote)
        {
            var desconto = CalcularDescontoPacote(quantidadeSessoes, duracaoMinutos);
            if (desconto <= 0m)
                return valorSessao;

            var comDesconto = Math.Round(valorSessao * (1m - desconto / 100m), 2, MidpointRounding.AwayFromZero);
            return Math.Max(0.01m, comDesconto);
        }

        public void DefinirExpediente(IEnumerable<JanelaExpediente> janelas)
        {
            var novas = janelas.ToList();
            var menorDuracao = DuracoesPermitidas.Count > 0 ? DuracoesPermitidas.Min() : DuracoesDisponiveis.Min();

            foreach (var j in novas)
            {
                if (!Enum.IsDefined(j.DiaSemana))
                    throw new DomainValidationException("Dia da semana inválido.");
                if (j.Inicio.Minute % PassoHorarioMinutos != 0 || j.Fim.Minute % PassoHorarioMinutos != 0
                    || j.Inicio.Second != 0 || j.Fim.Second != 0)
                    throw new DomainValidationException($"Use horários em intervalos de {PassoHorarioMinutos} minutos.");
                if (j.Fim <= j.Inicio)
                    throw new DomainValidationException($"{NomeDia(j.DiaSemana)}: o fim ({j.Fim:HH\\:mm}) deve ser depois do início ({j.Inicio:HH\\:mm}).");
                if ((j.Fim - j.Inicio).TotalMinutes < menorDuracao)
                    throw new DomainValidationException($"{NomeDia(j.DiaSemana)}: a janela {j.Inicio:HH\\:mm}–{j.Fim:HH\\:mm} é menor que a menor sessão ({menorDuracao} min).");
            }

            foreach (var dia in novas.GroupBy(j => j.DiaSemana))
            {
                var ordenadas = dia.OrderBy(j => j.Inicio).ToList();
                for (var i = 1; i < ordenadas.Count; i++)
                    if (ordenadas[i].Inicio < ordenadas[i - 1].Fim)
                        throw new DomainValidationException($"{NomeDia(dia.Key)}: as janelas {ordenadas[i - 1].Inicio:HH\\:mm}–{ordenadas[i - 1].Fim:HH\\:mm} e {ordenadas[i].Inicio:HH\\:mm}–{ordenadas[i].Fim:HH\\:mm} se sobrepõem.");
            }

            _janelas.Clear();
            _janelas.AddRange(novas);
        }

        public IEnumerable<JanelaExpediente> ObterJanelas(DayOfWeek dia) =>
            _janelas.Where(j => j.DiaSemana == dia).OrderBy(j => j.Inicio);

        // A consulta [inicio, fim) em horário local cabe inteira em alguma janela do dia?
        public bool DentroDoExpediente(DateTime inicioLocal, DateTime fimLocal)
        {
            if (fimLocal.Date != inicioLocal.Date && fimLocal.TimeOfDay != TimeSpan.Zero)
                return false;

            var inicio = TimeOnly.FromDateTime(inicioLocal);
            var fim = fimLocal.Date > inicioLocal.Date ? TimeOnly.MaxValue : TimeOnly.FromDateTime(fimLocal);
            return ObterJanelas(inicioLocal.DayOfWeek).Any(j => j.Inicio <= inicio && fim <= j.Fim);
        }

        public decimal ValorSugerido(Enums.TipoAtendimento tipo) =>
            tipo == Enums.TipoAtendimento.Social ? ValorSessaoSocialPadrao : ValorSessaoPadrao;

        private static void ValidarValor(decimal valor, string rotulo)
        {
            if (valor < Paciente.ValorSessaoMinimo || valor > Paciente.ValorSessaoMaximo)
                throw new DomainValidationException($"O valor {rotulo} deve estar entre R$ {Paciente.ValorSessaoMinimo:N2} e R$ {Paciente.ValorSessaoMaximo:N2}.");
            if (decimal.Round(valor, 2) != valor)
                throw new DomainValidationException($"O valor {rotulo} deve ter no máximo 2 casas decimais.");
        }

        private static string Limitar(string? texto, int max)
        {
            texto = texto?.Trim() ?? string.Empty;
            if (texto.Length > max)
                throw new DomainValidationException($"Texto muito longo (máximo {max} caracteres).");
            return texto;
        }

        public static string NomeDia(DayOfWeek dia) => dia switch
        {
            DayOfWeek.Sunday => "Domingo",
            DayOfWeek.Monday => "Segunda",
            DayOfWeek.Tuesday => "Terça",
            DayOfWeek.Wednesday => "Quarta",
            DayOfWeek.Thursday => "Quinta",
            DayOfWeek.Friday => "Sexta",
            _ => "Sábado"
        };
    }

    public class JanelaExpediente
    {
        public DayOfWeek DiaSemana { get; private set; }
        public TimeOnly Inicio { get; private set; }
        public TimeOnly Fim { get; private set; }

        protected JanelaExpediente() { } // EF Core

        public JanelaExpediente(DayOfWeek diaSemana, TimeOnly inicio, TimeOnly fim)
        {
            DiaSemana = diaSemana;
            Inicio = inicio;
            Fim = fim;
        }
    }

    public class PrecoDuracao
    {
        public int DuracaoMinutos { get; private set; }
        public decimal ValorPadrao { get; private set; }
        public decimal ValorSocial { get; private set; }

        protected PrecoDuracao() { } // EF Core

        public PrecoDuracao(int duracaoMinutos, decimal valorPadrao, decimal valorSocial)
        {
            DuracaoMinutos = duracaoMinutos;
            ValorPadrao = valorPadrao;
            ValorSocial = valorSocial;
        }
    }
}
