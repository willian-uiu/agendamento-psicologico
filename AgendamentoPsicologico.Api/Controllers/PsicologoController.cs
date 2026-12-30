using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/psicologo")]
    public class PsicologoController : ControllerBase
    {
        public record PerfilPublicoResponse(
            Guid Id,
            string NomeExibicao,
            string Crp,
            string Abordagem,
            string Bio,
            string Modalidade,
            int QuantidadeMinimaPacote,
            decimal DescontoPacotePercentual,
            int MaximoSessoesPorPacote,
            int DuracaoMinimaDescontoPacote,
            IReadOnlyList<int> DuracoesPermitidas);

        // Página pública do paciente: só dados de apresentação e regra de pacote (sem e-mails, valores ou agenda)
        [HttpGet("perfil")]
        [AllowAnonymous]
        [EnableRateLimiting("Disponibilidade")]
        public async Task<IActionResult> ObterPerfil([FromServices] PsicologoAtual psicologoAtual)
        {
            var p = await psicologoAtual.ObterAsync();
            return Ok(new PerfilPublicoResponse(
                p.Id,
                p.NomeExibicao,
                p.Crp,
                p.Abordagem,
                p.Bio,
                p.Modalidade,
                p.QuantidadeMinimaPacote,
                p.DescontoPacotePercentual,
                AgendarConsultaUseCase.MaximoSessoesPorPacote,
                Psicologo.DuracaoMinimaDescontoPacote,
                p.DuracoesPermitidas.OrderBy(d => d).ToList()));
        }
    }
}
