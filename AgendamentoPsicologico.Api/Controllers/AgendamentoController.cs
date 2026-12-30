using Microsoft.AspNetCore.Mvc;
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces; // <-- Novo Using
using AgendamentoPsicologico.Api.Extensions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class AgendamentosController : ControllerBase
    {
        private readonly AgendarConsultaUseCase _agendarConsultaUseCase;
        private readonly IAgendaPsicologoService _agendaPsicologoService; // <-- Nova dependência
        private readonly AgendaOptions _agenda;

        // Injetamos a nova interface no construtor
        public AgendamentosController(
            AgendarConsultaUseCase agendarConsultaUseCase,
            IAgendaPsicologoService agendaPsicologoService,
            AgendaOptions agenda)
        {
            _agendarConsultaUseCase = agendarConsultaUseCase;
            _agendaPsicologoService = agendaPsicologoService;
            _agenda = agenda;
        }

        public record AgendarRequest(Guid PsicologoId, DateTime DataHora, int? DuracaoMinutos = null);
        public record AgendarPacoteRequest(Guid PsicologoId, IReadOnlyList<DateTime> DatasHoras, int? DuracaoMinutos = null);

        [HttpPost]
        [EnableRateLimiting("Agendar")]
        public async Task<IActionResult> Agendar([FromBody] AgendarRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (request.PsicologoId != _agenda.PsicologoId)
                return NotFound(new { Erro = "Psicólogo não encontrado." });

            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido ou sem identificação de usuário.");

            // Exceções de domínio viram 400/403/409/422 no DomainExceptionHandler
            var consulta = await _agendarConsultaUseCase.ExecutarAsync(
                pacienteId,
                request.PsicologoId,
                request.DataHora,
                request.DuracaoMinutos);

            return Ok(new
            {
                Mensagem = "Agendamento iniciado com sucesso. Aguardando pagamento.",
                ConsultaId = consulta.Id,
                consulta.Valor,
                consulta.DuracaoMinutos,
                consulta.ExpiraEm
            });
        }

        [HttpPost("pacote")]
        [EnableRateLimiting("Agendar")]
        public async Task<IActionResult> AgendarPacote(
            [FromBody] AgendarPacoteRequest request,
            [FromServices] AgendarPacoteUseCase useCase)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (request.PsicologoId != _agenda.PsicologoId)
                return NotFound(new { Erro = "Psicólogo não encontrado." });

            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido ou sem identificação de usuário.");

            var resultado = await useCase.ExecutarAsync(pacienteId, request.PsicologoId, request.DatasHoras, request.DuracaoMinutos);

            return Ok(new
            {
                Mensagem = resultado.Consultas.Count > 1
                    ? "Pacote de agendamentos iniciado com sucesso. Aguardando pagamento."
                    : "Agendamento iniciado com sucesso. Aguardando pagamento.",
                resultado.PacoteId,
                ConsultaId = resultado.Consultas.Count == 1 ? resultado.Consultas[0].Id : (Guid?)null,
                resultado.ValorUnitarioOriginal,
                resultado.ValorUnitarioComDesconto,
                resultado.DescontoPercentual,
                resultado.ValorTotal,
                resultado.DuracaoMinutos,
                resultado.ExpiraEm,
                Consultas = resultado.Consultas.Select(c => new
                {
                    c.Id,
                    c.DataHora,
                    c.DataFim,
                    c.Valor
                })
            });
        }

        [HttpGet("disponibilidade")]
        [AllowAnonymous]
        [EnableRateLimiting("Disponibilidade")]
        public async Task<IActionResult> ObterDisponibilidade(
            [FromQuery] Guid psicologoId,
            [FromQuery] int? duracaoMinutos,
            [FromServices] ObterHorariosDisponiveisUseCase useCase,
            [FromServices] IPacienteRepository pacienteRepository,
            [FromServices] PsicologoAtual psicologoAtual)
        {
            if (psicologoId != _agenda.PsicologoId)
                return NotFound(new { Erro = "Psicólogo não encontrado." });

            var psicologo = await psicologoAtual.ObterAsync();
            int duracao;

            if (duracaoMinutos.HasValue)
            {
                if (!psicologo.DuracoesPermitidas.Contains(duracaoMinutos.Value))
                    return BadRequest(new { Erro = "Duração de sessão não oferecida pelo psicólogo." });
                duracao = duracaoMinutos.Value;
            }
            else
            {
                // Logado: horários em que a sessão padrão do paciente cabe. Anônimo: duração padrão.
                duracao = psicologo.DuracaoPadraoMinutos;
                if (User.ObterPacienteId() is { } pacienteId
                    && await pacienteRepository.ObterPorIdAsync(pacienteId) is { } paciente)
                    duracao = paciente.DuracaoMinutos;
            }

            var horarios = await useCase.ExecutarAsync(psicologoId, duracao);
            return Ok(horarios);
        }

        public record CancelarConsultaRequest([StringLength(500)] string? Motivo);
        public record ReagendarConsultaRequest(DateTime NovaDataHora);

        public record MinhaConsultaResponse(
            Guid Id,
            DateTime DataHora,
            DateTime DataFim,
            int DuracaoMinutos,
            decimal Valor,
            string Status,
            DateTime? CanceladaEm,
            string? MotivoCancelamento,
            bool Futura,
            bool PodeCancelar,
            bool PodeReagendar,
            int QuantidadeReagendamentos,
            DateTime? DataHoraAnterior,
            bool CancelamentoBloqueadoPorReagendamento,
            Guid? PacoteId,
            decimal DescontoPercentual);

        [HttpGet("minhas")]
        [EnableRateLimiting("Status")]
        public async Task<IActionResult> ListarMinhasConsultas([FromServices] IConsultaRepository repository)
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido ou sem identificação de usuário.");

            var agora = DateTime.UtcNow;
            var consultas = await repository.ObterPorPacienteAsync(pacienteId);

            // Exibe consultas ativas, confirmadas/pagas passadas e cancelamentos explícitos (omite Pix pendentes que só expiraram)
            var visiveis = consultas
                .Where(c => c.Status != StatusConsulta.Cancelada || c.EhCancelamentoExplicito)
                .Where(c => !(c.Status == StatusConsulta.Pendente && c.PendenteVencida(agora)))
                .Select(c => new MinhaConsultaResponse(
                    c.Id,
                    c.DataHora,
                    c.DataFim,
                    c.DuracaoMinutos,
                    c.Valor,
                    c.Status.ToString(),
                    c.CanceladaEm,
                    c.MotivoCancelamento,
                    c.DataHora > agora,
                    c.PodeSerCanceladaPeloPaciente(agora),
                    c.PodeSerReagendadaPeloPaciente(agora),
                    c.QuantidadeReagendamentos,
                    c.DataHoraAnterior,
                    c.CancelamentoOnlineBloqueado,
                    c.PacoteId,
                    c.DescontoPercentual))
                .ToList();

            return Ok(visiveis);
        }

        [HttpPost("{id:guid}/cancelar")]
        [EnableRateLimiting("Agendar")]
        public async Task<IActionResult> CancelarMinhaConsulta(
            Guid id,
            [FromBody] CancelarConsultaRequest? request,
            [FromServices] CancelarConsultaUseCase useCase)
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido ou sem identificação de usuário.");

            var email = User.FindFirst(ClaimTypes.Email)?.Value
                ?? User.FindFirst("email")?.Value
                ?? pacienteId.ToString();

            var resultado = await useCase.ExecutarAsync(id, email, request?.Motivo, porAdmin: false, pacienteIdEsperado: pacienteId);
            if (!resultado.Encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(new
            {
                Mensagem = resultado.EstavaPaga
                    ? "Consulta cancelada. O consultório foi notificado para tratar o estorno ou reagendamento."
                    : "Reserva cancelada com sucesso.",
                resultado.EstavaPaga
            });
        }

        [HttpGet("{id:guid}/horarios-reagendamento")]
        [EnableRateLimiting("Disponibilidade")]
        public async Task<IActionResult> ObterHorariosReagendamento(
            Guid id,
            [FromServices] ReagendarConsultaUseCase useCase)
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido ou sem identificação de usuário.");

            var horarios = await useCase.ObterHorariosAsync(id, porAdmin: false, pacienteIdEsperado: pacienteId);
            if (horarios == null)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(horarios);
        }

        [HttpPost("{id:guid}/reagendar")]
        [EnableRateLimiting("Agendar")]
        public async Task<IActionResult> ReagendarMinhaConsulta(
            Guid id,
            [FromBody] ReagendarConsultaRequest request,
            [FromServices] ReagendarConsultaUseCase useCase)
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido ou sem identificação de usuário.");

            var email = User.FindFirst(ClaimTypes.Email)?.Value
                ?? User.FindFirst("email")?.Value
                ?? pacienteId.ToString();

            var resultado = await useCase.ExecutarAsync(id, request.NovaDataHora, email, porAdmin: false, pacienteIdEsperado: pacienteId);
            if (!resultado.Encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(new
            {
                Mensagem = "Consulta reagendada com sucesso. Você receberá um e-mail com o convite atualizado.",
                resultado.DataHoraAnterior,
                resultado.NovaDataHora,
                resultado.NovoFim,
                resultado.QuantidadeReagendamentos,
                resultado.CancelamentoOnlineBloqueado
            });
        }

        [HttpGet("{id}/status")]
        [EnableRateLimiting("Status")] // Polling do frontend a cada 3s
        public async Task<IActionResult> ObterStatus(Guid id, [FromServices] IConsultaRepository repository)
        {
            var consulta = await repository.ObterPorIdAsync(id);

            // 404 também para consulta de outro paciente, para não revelar que o ID existe
            if (consulta == null || consulta.PacienteId != User.ObterPacienteId())
                return NotFound(new { Erro = "Consulta não encontrada." });

            // Retorna o status atual (ex: 0 = Pendente, 1 = Paga, 2 = Confirmada)
            return Ok(new { status = consulta.Status.ToString() });
        }

        [HttpGet("pacotes/{pacoteId:guid}/status")]
        [EnableRateLimiting("Status")]
        public async Task<IActionResult> ObterStatusPacote(Guid pacoteId, [FromServices] IConsultaRepository repository)
        {
            var pacienteId = User.ObterPacienteId();
            var consultas = await repository.ObterPorPacoteIdAsync(pacoteId);

            // 404 também para pacote de outro paciente (anti-IDOR)
            if (consultas.Count == 0 || !consultas.All(c => c.PacienteId == pacienteId))
                return NotFound(new { Erro = "Pacote não encontrado." });

            string statusAgregado;
            if (consultas.Any(c => c.Status == StatusConsulta.AguardandoRemarcacao))
                statusAgregado = StatusConsulta.AguardandoRemarcacao.ToString();
            else if (consultas.All(c => c.Status is StatusConsulta.Confirmada or StatusConsulta.Paga))
                statusAgregado = StatusConsulta.Confirmada.ToString();
            else if (consultas.All(c => c.Status == StatusConsulta.Cancelada))
                statusAgregado = StatusConsulta.Cancelada.ToString();
            else
                statusAgregado = StatusConsulta.Pendente.ToString();

            return Ok(new
            {
                status = statusAgregado,
                quantidadeTotal = consultas.Count,
                quantidadeConfirmadas = consultas.Count(c => c.Status is StatusConsulta.Confirmada or StatusConsulta.Paga),
                quantidadeAguardandoRemarcacao = consultas.Count(c => c.Status == StatusConsulta.AguardandoRemarcacao)
            });
        }

        [HttpGet("metricas-semanais")]
        [Authorize(Policy = "AdminOnly")]
        [EnableRateLimiting("Admin")]
        public async Task<IActionResult> ObterMetricasSemanais([FromServices] ObterMetricasSemanaisUseCase useCase)
        {
            var metricas = await useCase.ExecutarAsync(_agenda.PsicologoId);
            return Ok(metricas);
        }

        [HttpGet("pacientes-recentes")]
        [Authorize(Policy = "AdminOnly")]
        [EnableRateLimiting("Admin")]
        public async Task<IActionResult> ObterPacientesRecentes([FromServices] ObterPacientesRecentesUseCase useCase)
        {
            var pacientes = await useCase.ExecutarAsync(_agenda.PsicologoId);
            return Ok(pacientes);
        }

        public record EvolucaoResponse(Guid Id, Guid PacienteId, string Notas, DateTime DataRegistro);

        [HttpGet("paciente/{pacienteId}/evolucao")]
        [Authorize(Policy = "AdminOnly")]
        [EnableRateLimiting("Admin")]
        public async Task<IActionResult> ObterEvolucoes(Guid pacienteId, [FromServices] ObterEvolucoesPacienteUseCase useCase)
        {
            var evolucoes = await useCase.ExecutarAsync(pacienteId, _agenda.PsicologoId);
            return Ok(evolucoes.Select(e => new EvolucaoResponse(e.Id, e.PacienteId, e.Notas, e.DataRegistro)));
        }

        public class EvolucaoDto
        {
            [Required, StringLength(20_000, MinimumLength = 1)]
            public string Notas { get; set; } = string.Empty;
        }

        [HttpPost("paciente/{pacienteId}/evolucao")]
        [Authorize(Policy = "AdminOnly")]
        [EnableRateLimiting("Admin")]
        [RequestSizeLimit(65_536)]
        public async Task<IActionResult> RegistrarEvolucao(Guid pacienteId, [FromBody] EvolucaoDto dto, [FromServices] RegistrarEvolucaoUseCase useCase)
        {
            var request = new RegistrarEvolucaoRequest { PacienteId = pacienteId, Notas = dto.Notas };
            var evolucao = await useCase.ExecutarAsync(_agenda.PsicologoId, request);
            return Ok(new EvolucaoResponse(evolucao.Id, evolucao.PacienteId, evolucao.Notas, evolucao.DataRegistro));
        }
    }
}
