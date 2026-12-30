using System.Security.Claims;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/admin/pendencias")]
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("Admin")]
    public class AdminPendenciasController : ControllerBase
    {
        private readonly PendenciasUseCase _useCase;

        public AdminPendenciasController(PendenciasUseCase useCase)
        {
            _useCase = useCase;
        }

        public record PendenciaResponse(
            Guid Id, string Tipo, string Descricao, DateTime CriadaEm, DateTime? ResolvidaEm, string? ResolvidaPor, string? Observacao,
            Guid ConsultaId, Guid? PacienteId, string? NomePaciente, string? EmailPaciente, DateTime? DataHora, int? DuracaoMinutos, decimal? Valor, string? StatusConsulta);

        public record ResolverRequest(string? Observacao);
        public record RemarcarRequest(DateTime DataHora);

        private string AdminEmail => User.FindFirst(ClaimTypes.Email)?.Value ?? "admin";

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] string? status)
        {
            var abertas = !string.Equals(status, "resolvidas", StringComparison.OrdinalIgnoreCase);
            var lista = await _useCase.ListarAsync(abertas);
            return Ok(lista.Select(x => new PendenciaResponse(
                x.Pendencia.Id, x.Pendencia.Tipo.ToString(), x.Pendencia.Descricao, x.Pendencia.CriadaEm,
                x.Pendencia.ResolvidaEm, x.Pendencia.ResolvidaPor, x.Pendencia.Observacao, x.Pendencia.ConsultaId,
                x.Consulta?.PacienteId, x.Consulta?.NomePaciente, x.Consulta?.EmailPaciente, x.Consulta?.DataHora,
                x.Consulta?.DuracaoMinutos, x.Consulta?.Valor, x.Consulta?.Status.ToString())));
        }

        [HttpGet("contagem")]
        public async Task<IActionResult> Contagem() => Ok(new { Abertas = await _useCase.ContarAbertasAsync() });

        [HttpPost("{id:guid}/resolver")]
        public async Task<IActionResult> Resolver(Guid id, [FromBody] ResolverRequest request)
        {
            await _useCase.ResolverAsync(id, AdminEmail, request.Observacao);
            return NoContent();
        }

        [HttpPost("{id:guid}/tentar-novamente")]
        public async Task<IActionResult> TentarNovamente(Guid id)
        {
            await _useCase.TentarNovamenteAsync(id, AdminEmail);
            return NoContent();
        }

        [HttpGet("{id:guid}/horarios")]
        public async Task<IActionResult> Horarios(Guid id) => Ok(await _useCase.ObterHorariosParaRemarcarAsync(id));

        [HttpPost("{id:guid}/remarcar")]
        public async Task<IActionResult> Remarcar(Guid id, [FromBody] RemarcarRequest request)
        {
            await _useCase.RemarcarAsync(id, request.DataHora.ToUniversalTime(), AdminEmail);
            return NoContent();
        }
    }
}
