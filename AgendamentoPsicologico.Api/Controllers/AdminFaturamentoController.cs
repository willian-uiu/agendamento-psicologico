using System.Globalization;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Exportacao;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/admin/faturamento")]
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("Admin")]
    public class AdminFaturamentoController : ControllerBase
    {
        private readonly AgendaOptions _agenda;
        private readonly ObterFaturamentoUseCase _useCase;

        public AdminFaturamentoController(AgendaOptions agenda, ObterFaturamentoUseCase useCase)
        {
            _agenda = agenda;
            _useCase = useCase;
        }

        [HttpGet]
        public async Task<IActionResult> Obter(
            [FromQuery] string? periodo,
            [FromQuery] string? inicio,
            [FromQuery] string? fim)
        {
            if (!TentarLerParametros(periodo, inicio, fim, out var periodoEnum, out var dataInicio, out var dataFim, out var erro))
                return BadRequest(new { Erro = erro });

            var resultado = await _useCase.ExecutarAsync(_agenda.PsicologoId, periodoEnum, dataInicio, dataFim);
            return Ok(resultado);
        }

        [HttpGet("exportar")]
        public async Task<IActionResult> ExportarReceitaSaude(
            [FromQuery] string? periodo,
            [FromQuery] string? inicio,
            [FromQuery] string? fim)
        {
            if (!TentarLerParametros(periodo, inicio, fim, out var periodoEnum, out var dataInicio, out var dataFim, out var erro))
                return BadRequest(new { Erro = erro });

            var resultado = await _useCase.ExecutarAsync(_agenda.PsicologoId, periodoEnum, dataInicio, dataFim);
            var bytes = GeradorPlanilhaReceitaSaude.Gerar(resultado);
            var nomeArquivo = GeradorPlanilhaReceitaSaude.NomeArquivo(resultado);

            Response.Headers.CacheControl = "no-store";
            return File(bytes, GeradorPlanilhaReceitaSaude.ContentTypeXlsx, nomeArquivo);
        }

        [HttpGet("exportar-lote")]
        public async Task<IActionResult> ExportarLoteReceitaSaude(
            [FromQuery] string? periodo,
            [FromQuery] string? inicio,
            [FromQuery] string? fim)
        {
            if (!TentarLerParametros(periodo, inicio, fim, out var periodoEnum, out var dataInicio, out var dataFim, out var erro))
                return BadRequest(new { Erro = erro });

            var resultado = await _useCase.ExecutarAsync(_agenda.PsicologoId, periodoEnum, dataInicio, dataFim);
            var bytes = GeradorLoteReceitaSaudeCsv.Gerar(resultado);
            var nomeArquivo = GeradorLoteReceitaSaudeCsv.NomeArquivo(resultado);

            Response.Headers.CacheControl = "no-store";
            return File(bytes, GeradorLoteReceitaSaudeCsv.ContentTypeCsv, nomeArquivo);
        }

        private static bool TentarLerParametros(
            string? periodo,
            string? inicio,
            string? fim,
            out PeriodoFaturamento periodoEnum,
            out DateOnly? dataInicio,
            out DateOnly? dataFim,
            out string? erro)
        {
            dataInicio = null;
            dataFim = null;
            erro = null;

            var periodoValor = string.IsNullOrWhiteSpace(periodo) ? "mes" : periodo.Trim();
            if (!Enum.TryParse(periodoValor, ignoreCase: true, out periodoEnum) || !Enum.IsDefined(periodoEnum))
            {
                erro = "Período inválido. Use: hoje, semana, mes, ano ou personalizado.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(inicio))
            {
                if (!DateOnly.TryParseExact(inicio.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedInicio))
                {
                    erro = "Data de início inválida. Use o formato yyyy-MM-dd.";
                    return false;
                }
                dataInicio = parsedInicio;
            }

            if (!string.IsNullOrWhiteSpace(fim))
            {
                if (!DateOnly.TryParseExact(fim.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedFim))
                {
                    erro = "Data de fim inválida. Use o formato yyyy-MM-dd.";
                    return false;
                }
                dataFim = parsedFim;
            }

            return true;
        }
    }
}
