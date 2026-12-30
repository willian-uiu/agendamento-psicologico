using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    // Consultório individual: um único psicólogo, identificado por Agenda:PsicologoId
    public class PsicologoAtual
    {
        private readonly IPsicologoRepository _repository;
        private readonly AgendaOptions _agenda;
        private Psicologo? _cache;

        public PsicologoAtual(IPsicologoRepository repository, AgendaOptions agenda)
        {
            _repository = repository;
            _agenda = agenda;
        }

        public Guid Id => _agenda.PsicologoId;

        public async Task<Psicologo> ObterAsync() =>
            _cache ??= await _repository.ObterPorIdAsync(_agenda.PsicologoId)
                ?? throw new InvalidOperationException("Psicólogo não inicializado no banco. Verifique o log de inicialização da API.");
    }

    public class InicializarPsicologoUseCase
    {
        private readonly IPsicologoRepository _repository;
        private readonly AgendaOptions _agenda;

        public InicializarPsicologoUseCase(IPsicologoRepository repository, AgendaOptions agenda)
        {
            _repository = repository;
            _agenda = agenda;
        }

        // Retorna true se criou o registro (primeira execução)
        public async Task<bool> ExecutarAsync(string? adminEmail)
        {
            var existente = await _repository.ObterPorIdAsync(_agenda.PsicologoId);
            if (existente != null)
            {
                // Permite definir o login depois, caso o primeiro start tenha ocorrido sem ADMIN_EMAIL
                if (string.IsNullOrWhiteSpace(existente.EmailLogin) && !string.IsNullOrWhiteSpace(adminEmail))
                {
                    existente.DefinirEmailLoginInicial(adminEmail);
                    await _repository.AtualizarAsync(existente);
                }
                return false;
            }

            var psicologo = new Psicologo(_agenda.PsicologoId, adminEmail ?? string.Empty, _agenda.PsicologoEmail);
            psicologo.AtualizarPerfil(
                "Dr. Nome do Psicólogo",
                "00/00000",
                "Terapia Cognitivo-Comportamental (TCC)",
                "Ofereço um espaço seguro e acolhedor para ajudar você a compreender seus pensamentos e superar desafios emocionais.",
                "Atendimento online");
            psicologo.DefinirSessoes(_agenda.ValorSessaoPadrao, _agenda.ValorSessaoSocialPadrao, _agenda.DuracoesPermitidas, _agenda.DuracaoPadraoMinutos);
            psicologo.DefinirExpediente(_agenda.JanelasIniciais()
                .Select(j => new JanelaExpediente(j.Dia, TimeOnly.FromTimeSpan(j.Inicio), TimeOnly.FromTimeSpan(j.Fim))));

            await _repository.AdicionarAsync(psicologo);
            return true;
        }
    }

    public record AtualizarPerfilPsicologoRequest(string NomeExibicao, string Crp, string Abordagem, string Bio, string Modalidade);

    public record PrecoDuracaoRequest(int DuracaoMinutos, decimal ValorPadrao, decimal ValorSocial);

    public record AtualizarSessoesPsicologoRequest(
        decimal ValorSessaoPadrao,
        decimal ValorSessaoSocialPadrao,
        IReadOnlyList<int> DuracoesPermitidas,
        int DuracaoPadraoMinutos,
        int QuantidadeMinimaPacote = 4,
        decimal DescontoPacotePercentual = 0m,
        IReadOnlyList<PrecoDuracaoRequest>? PrecosDuracao = null);

    public record JanelaRequest(DayOfWeek Dia, TimeOnly Inicio, TimeOnly Fim);

    public record ConsultaForaDoHorario(Guid ConsultaId, Guid PacienteId, string NomePaciente, DateTime DataHora, DateTime DataFim, StatusConsulta Status);

    public class AtualizarConfiguracoesPsicologoUseCase
    {
        private readonly PsicologoAtual _psicologoAtual;
        private readonly IPsicologoRepository _repository;
        private readonly IPacienteRepository _pacienteRepository;
        private readonly IConsultaRepository _consultaRepository;
        private readonly AgendaOptions _agenda;

        public AtualizarConfiguracoesPsicologoUseCase(
            PsicologoAtual psicologoAtual,
            IPsicologoRepository repository,
            IPacienteRepository pacienteRepository,
            IConsultaRepository consultaRepository,
            AgendaOptions agenda)
        {
            _psicologoAtual = psicologoAtual;
            _repository = repository;
            _pacienteRepository = pacienteRepository;
            _consultaRepository = consultaRepository;
            _agenda = agenda;
        }

        public async Task AtualizarPerfilAsync(AtualizarPerfilPsicologoRequest request)
        {
            var psicologo = await _psicologoAtual.ObterAsync();
            psicologo.AtualizarPerfil(request.NomeExibicao, request.Crp, request.Abordagem, request.Bio, request.Modalidade);
            await _repository.AtualizarAsync(psicologo);
        }

        public async Task AtualizarSessoesAsync(AtualizarSessoesPsicologoRequest request)
        {
            var psicologo = await _psicologoAtual.ObterAsync();

            // Não remove por baixo dos panos a duração de quem já a usa (decisão: bloquear e informar)
            var emUso = await _pacienteRepository.ContarPorDuracaoAsync();
            var removidasEmUso = emUso
                .Where(d => !request.DuracoesPermitidas.Contains(d.Key) && d.Value > 0)
                .OrderBy(d => d.Key)
                .ToList();
            if (removidasEmUso.Count > 0)
            {
                var detalhes = string.Join("; ", removidasEmUso.Select(d =>
                    $"{d.Value} {(d.Value == 1 ? "paciente usa" : "pacientes usam")} {d.Key} min"));
                throw new DomainValidationException($"{detalhes}. Altere a duração desses pacientes antes de remover a opção.");
            }

            psicologo.DefinirSessoes(
                request.ValorSessaoPadrao,
                request.ValorSessaoSocialPadrao,
                request.DuracoesPermitidas,
                request.DuracaoPadraoMinutos,
                request.QuantidadeMinimaPacote,
                request.DescontoPacotePercentual,
                request.PrecosDuracao?.Select(p => new PrecoDuracao(p.DuracaoMinutos, p.ValorPadrao, p.ValorSocial)));
            await _repository.AtualizarAsync(psicologo);
        }

        // Salva e devolve as consultas futuras que ficaram fora do novo expediente (não são canceladas)
        public async Task<IReadOnlyList<ConsultaForaDoHorario>> AtualizarExpedienteAsync(IEnumerable<JanelaRequest> janelas)
        {
            var psicologo = await _psicologoAtual.ObterAsync();
            psicologo.DefinirExpediente(janelas.Select(j => new JanelaExpediente(j.Dia, j.Inicio, j.Fim)));
            await _repository.AtualizarAsync(psicologo);

            var agora = DateTime.UtcNow;
            var fuso = _agenda.ObterFusoHorario();
            var futuras = await _consultaRepository.ObterPorPsicologoEPeriodoAsync(psicologo.Id, agora, agora.AddYears(1));

            return futuras
                .Where(c => c.OcupaHorario(agora))
                .Where(c => !psicologo.DentroDoExpediente(
                    TimeZoneInfo.ConvertTimeFromUtc(c.DataHora, fuso),
                    TimeZoneInfo.ConvertTimeFromUtc(c.DataFim, fuso)))
                .OrderBy(c => c.DataHora)
                .Select(c => new ConsultaForaDoHorario(c.Id, c.PacienteId, c.NomePaciente, c.DataHora, c.DataFim, c.Status))
                .ToList();
        }
    }
}
