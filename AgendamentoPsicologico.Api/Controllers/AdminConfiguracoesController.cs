using System.Security.Claims;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/admin")]
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("Admin")]
    public class AdminConfiguracoesController : ControllerBase
    {
        public record JanelaDto(int Dia, string Inicio, string Fim);
        public record PrecoDuracaoDto(int DuracaoMinutos, decimal ValorPadrao, decimal ValorSocial);

        public record ConfiguracoesResponse(
            string NomeExibicao, string Crp, string Abordagem, string Bio, string Modalidade,
            decimal ValorSessaoPadrao, decimal ValorSessaoSocialPadrao, IReadOnlyList<int> DuracoesPermitidas, int DuracaoPadraoMinutos,
            int QuantidadeMinimaPacote, decimal DescontoPacotePercentual,
            IReadOnlyList<PrecoDuracaoDto> PrecosDuracao,
            IReadOnlyList<JanelaDto> Expediente,
            IReadOnlyList<int> DuracoesDisponiveis, int PassoHorarioMinutos, int BioTamanhoMaximo, decimal ValorMinimo, decimal ValorMaximo,
            int QuantidadeMinimaPacoteMin, int QuantidadeMinimaPacoteMax, decimal DescontoPacoteMaximo, int DuracaoMinimaDescontoPacote);

        public record AtualizarExpedienteRequest(IReadOnlyList<JanelaDto> Janelas);

        public record ConsultaForaDto(Guid ConsultaId, Guid PacienteId, string NomePaciente, DateTime DataHora, DateTime DataFim, string Status);

        // Usado pelo front para proteger as páginas do painel com a mesma regra da API
        [HttpGet("me")]
        public IActionResult Me() => Ok(new { Email = User.FindFirst(ClaimTypes.Email)?.Value });

        // Agenda do dia (fuso do consultório), lida pela conta de serviço: não depende da conta do login
        [HttpGet("agenda-hoje")]
        public async Task<IActionResult> AgendaHoje([FromServices] IAgendaPsicologoService agenda, [FromServices] AgendaOptions opcoes)
        {
            var fuso = opcoes.ObterFusoHorario();
            var hojeLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso).Date;
            var inicio = TimeZoneInfo.ConvertTimeToUtc(hojeLocal, fuso);
            var fim = TimeZoneInfo.ConvertTimeToUtc(hojeLocal.AddDays(1), fuso);
            return Ok(await agenda.ObterEventosAsync(inicio, fim));
        }

        [HttpGet("configuracoes")]
        public async Task<IActionResult> Obter([FromServices] PsicologoAtual psicologoAtual)
        {
            var p = await psicologoAtual.ObterAsync();
            return Ok(new ConfiguracoesResponse(
                p.NomeExibicao, p.Crp, p.Abordagem, p.Bio, p.Modalidade,
                p.ValorSessaoPadrao, p.ValorSessaoSocialPadrao, p.DuracoesPermitidas, p.DuracaoPadraoMinutos,
                p.QuantidadeMinimaPacote, p.DescontoPacotePercentual,
                p.ObterTabelaPrecos().Select(x => new PrecoDuracaoDto(x.DuracaoMinutos, x.ValorPadrao, x.ValorSocial)).ToList(),
                p.Janelas.OrderBy(j => j.DiaSemana).ThenBy(j => j.Inicio)
                    .Select(j => new JanelaDto((int)j.DiaSemana, j.Inicio.ToString("HH:mm"), j.Fim.ToString("HH:mm"))).ToList(),
                Psicologo.DuracoesDisponiveis, Psicologo.PassoHorarioMinutos, Psicologo.BioTamanhoMaximo,
                Paciente.ValorSessaoMinimo, Paciente.ValorSessaoMaximo,
                Psicologo.QuantidadeMinimaPacoteMin, Psicologo.QuantidadeMinimaPacoteMax, Psicologo.DescontoPacoteMaximo,
                Psicologo.DuracaoMinimaDescontoPacote));
        }

        [HttpPut("configuracoes/perfil")]
        public async Task<IActionResult> AtualizarPerfil([FromBody] AtualizarPerfilPsicologoRequest request, [FromServices] AtualizarConfiguracoesPsicologoUseCase useCase)
        {
            await useCase.AtualizarPerfilAsync(request);
            return NoContent();
        }

        [HttpPut("configuracoes/sessoes")]
        public async Task<IActionResult> AtualizarSessoes([FromBody] AtualizarSessoesPsicologoRequest request, [FromServices] AtualizarConfiguracoesPsicologoUseCase useCase)
        {
            await useCase.AtualizarSessoesAsync(request);
            return NoContent();
        }

        [HttpPut("configuracoes/expediente")]
        public async Task<IActionResult> AtualizarExpediente([FromBody] AtualizarExpedienteRequest request, [FromServices] AtualizarConfiguracoesPsicologoUseCase useCase)
        {
            var janelas = new List<JanelaRequest>();
            foreach (var j in request.Janelas ?? [])
            {
                if (j.Dia is < 0 or > 6 || !TimeOnly.TryParseExact(j.Inicio, "HH:mm", out var inicio) || !TimeOnly.TryParseExact(j.Fim, "HH:mm", out var fim))
                    return BadRequest(new { Erro = "Janela inválida. Use dia 0-6 e horários no formato HH:mm." });
                janelas.Add(new JanelaRequest((DayOfWeek)j.Dia, inicio, fim));
            }

            var fora = await useCase.AtualizarExpedienteAsync(janelas);
            return Ok(new
            {
                ConsultasForaDoHorario = fora.Select(c => new ConsultaForaDto(c.ConsultaId, c.PacienteId, c.NomePaciente, c.DataHora, c.DataFim, c.Status.ToString()))
            });
        }
    }
}
