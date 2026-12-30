using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.ReadModels;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/admin/pacientes")]
    [Authorize(Policy = "AdminOnly")]
    [EnableRateLimiting("Admin")]
    public class AdminPacientesController : ControllerBase
    {
        private readonly AgendaOptions _agenda;

        public AdminPacientesController(AgendaOptions agenda)
        {
            _agenda = agenda;
        }

        public record OpcoesAtendimentoResponse(decimal ValorSessaoPadrao, decimal ValorSessaoSocialPadrao, IReadOnlyList<int> DuracoesPermitidas, decimal ValorMinimo, decimal ValorMaximo);

        public record PacienteResumoResponse(Guid Id, string Nome, string Email, string Tipo, decimal ValorSessao, int DuracaoMinutos, bool Ativo, DateTime? UltimaSessao, DateTime? ExcluidoEm);

        public record ConsultaResponse(
            Guid Id,
            DateTime DataHora,
            DateTime DataFim,
            int DuracaoMinutos,
            decimal Valor,
            string Status,
            DateTime? PagoEm,
            string FormaPagamento,
            int? Parcelas,
            DateTime? PagamentoAlteradoManualmenteEm,
            string? PagamentoAlteradoManualmentePor,
            string? ObservacaoPagamento,
            DateTime? CanceladaEm,
            string? CanceladaPor,
            string? MotivoCancelamento,
            bool PodeCancelar,
            bool PodeReagendar,
            bool PodeConfirmarPagamentoManual,
            bool PodeReverterPagamentoManual,
            bool PodeEstornarPassada,
            int QuantidadeReagendamentos,
            DateTime? DataHoraAnterior,
            Guid? PacoteId,
            decimal DescontoPercentual);

        public record CancelarConsultaAdminRequest([StringLength(500)] string? Motivo);
        public record ReagendarConsultaAdminRequest(DateTime NovaDataHora);
        public record ConfirmarPagamentoManualRequest(
            string FormaPagamento,
            DateTime? PagoEm,
            [StringLength(500)] string? Observacao,
            bool NotificarEAgenda = true,
            bool AplicarAoPacote = true);
        public record ReverterPagamentoManualRequest([Required, StringLength(500)] string Motivo);

        public record EvolucaoResponse(Guid Id, string Notas, DateTime DataRegistro);

        public record PacienteDetalheResponse(
            Guid Id, string Nome, string Email, string Cpf, string TelefoneWhatsApp, DateTime DataNascimento,
            string Cep, string EnderecoCompleto, string NomeContatoEmergencia, string NumeroContatoEmergencia,
            DateTime DataCadastro, string Tipo, decimal ValorSessao, int DuracaoMinutos, bool Ativo,
            DateTime? CondicoesAtualizadasEm, string? CondicoesAtualizadasPor,
            DateTime? ExcluidoEm, string? ExcluidoPor,
            IReadOnlyList<ConsultaResponse> Consultas, IReadOnlyList<EvolucaoResponse> Evolucoes);

        public record AtualizarCondicoesRequest(string Tipo, decimal ValorSessao, int DuracaoMinutos, bool Ativo);

        [HttpGet("opcoes")]
        public async Task<IActionResult> ObterOpcoes([FromServices] PsicologoAtual psicologoAtual)
        {
            var psicologo = await psicologoAtual.ObterAsync();
            return Ok(new OpcoesAtendimentoResponse(
                psicologo.ValorSessaoPadrao,
                psicologo.ValorSessaoSocialPadrao,
                psicologo.DuracoesPermitidas,
                Agendamentos.Domain.Entities.Paciente.ValorSessaoMinimo,
                Agendamentos.Domain.Entities.Paciente.ValorSessaoMaximo));
        }

        [HttpGet]
        public async Task<IActionResult> Listar(
            [FromServices] ListarPacientesUseCase useCase,
            [FromQuery] string? busca,
            [FromQuery] string? tipo,
            [FromQuery] string? status,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanhoPagina = 20)
        {
            TipoAtendimento? filtroTipo = Enum.TryParse<TipoAtendimento>(tipo, true, out var t) ? t : null;
            var filtroStatus = Enum.TryParse<FiltroStatusPaciente>(status, true, out var s) ? s : FiltroStatusPaciente.Todos;

            var resultado = await useCase.ExecutarAsync(new FiltroPacientes(busca, filtroTipo, filtroStatus, pagina, tamanhoPagina));

            return Ok(new
            {
                Itens = resultado.Itens.Select(p => new PacienteResumoResponse(
                    p.Id, p.Nome, p.Email, p.TipoAtendimento.ToString(), p.ValorSessao, p.DuracaoMinutos, p.Ativo, p.UltimaSessao, p.ExcluidoEm)),
                resultado.Total,
                resultado.Pagina,
                resultado.TamanhoPagina
            });
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> ObterDetalhe(Guid id, [FromServices] ObterPacienteDetalheUseCase useCase)
        {
            var detalhe = await useCase.ExecutarAsync(id, _agenda.PsicologoId);
            if (detalhe == null)
                return NotFound(new { Erro = "Paciente não encontrado." });

            var p = detalhe.Paciente;
            var agora = DateTime.UtcNow;
            return Ok(new PacienteDetalheResponse(
                p.Id, p.Nome, p.Email, p.CPF, p.TelefoneWhatsApp, p.DataNascimento,
                p.CEP, p.EnderecoCompleto, p.NomeContatoEmergencia, p.NumeroContatoEmergencia,
                p.DataCadastro, p.TipoAtendimento.ToString(), p.ValorSessao, p.DuracaoMinutos, p.Ativo,
                p.CondicoesAtualizadasEm, p.CondicoesAtualizadasPor,
                p.ExcluidoEm, p.ExcluidoPor,
                detalhe.Consultas.Select(c => new ConsultaResponse(
                    c.Id, c.DataHora, c.DataFim, c.DuracaoMinutos, c.Valor, c.Status.ToString(),
                    c.PagoEm, c.FormaPagamento.ToString(), c.Parcelas,
                    c.PagamentoAlteradoManualmenteEm, c.PagamentoAlteradoManualmentePor, c.ObservacaoPagamento,
                    c.CanceladaEm, c.CanceladaPor, c.MotivoCancelamento,
                    c.Status != StatusConsulta.Cancelada && c.DataHora > agora,
                    c.PodeSerReagendadaPeloAdmin(agora),
                    c.PodeConfirmarPagamentoManual(),
                    c.PodeReverterPagamentoManual(agora),
                    c.PodeEstornarConsultaPassada(agora),
                    c.QuantidadeReagendamentos,
                    c.DataHoraAnterior,
                    c.PacoteId, c.DescontoPercentual)).ToList(),
                detalhe.Evolucoes.Select(e => new EvolucaoResponse(e.Id, e.Notas, e.DataRegistro)).ToList()));
        }

        [HttpPut("{id:guid}/condicoes")]
        public async Task<IActionResult> AtualizarCondicoes(Guid id, [FromBody] AtualizarCondicoesRequest request, [FromServices] AtualizarCondicoesPacienteUseCase useCase)
        {
            if (!Enum.TryParse<TipoAtendimento>(request.Tipo, true, out var tipo) || !Enum.IsDefined(tipo))
                return BadRequest(new { Erro = "Tipo de atendimento inválido. Use 'Padrao' ou 'Social'." });

            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";

            var encontrado = await useCase.ExecutarAsync(
                id,
                new AtualizarCondicoesPacienteRequest(tipo, request.ValorSessao, request.DuracaoMinutos, request.Ativo),
                adminEmail);

            return encontrado ? NoContent() : NotFound(new { Erro = "Paciente não encontrado." });
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Excluir(Guid id, [FromServices] ExcluirPacienteUseCase useCase)
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var resultado = await useCase.ExecutarAsync(id, adminEmail);
            if (!resultado.Encontrado)
                return NotFound(new { Erro = "Paciente não encontrado." });

            return Ok(new
            {
                Mensagem = resultado.PendentesCanceladas > 0
                    ? $"Paciente excluído com sucesso ({resultado.PendentesCanceladas} reserva(s) pendente(s) cancelada(s)). Prontuário e dados fiscais foram preservados."
                    : "Paciente excluído com sucesso. Prontuário e dados fiscais foram preservados.",
                resultado.PendentesCanceladas
            });
        }

        [HttpPost("{id:guid}/restaurar")]
        public async Task<IActionResult> Restaurar(Guid id, [FromServices] RestaurarPacienteUseCase useCase)
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var encontrado = await useCase.ExecutarAsync(id, adminEmail);
            if (!encontrado)
                return NotFound(new { Erro = "Paciente não encontrado." });

            return Ok(new { Mensagem = "Paciente restaurado com sucesso." });
        }

        [HttpPost("/api/admin/consultas/{id:guid}/cancelar")]
        public async Task<IActionResult> CancelarConsulta(
            Guid id,
            [FromBody] CancelarConsultaAdminRequest? request,
            [FromServices] CancelarConsultaUseCase useCase)
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var resultado = await useCase.ExecutarAsync(id, adminEmail, request?.Motivo, porAdmin: true);
            if (!resultado.Encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(new
            {
                Mensagem = resultado.EstavaPaga
                    ? "Consulta cancelada. Foi aberta uma pendência para acompanhar o estorno/reagendamento."
                    : "Consulta cancelada com sucesso.",
                resultado.EstavaPaga
            });
        }

        [HttpGet("/api/admin/consultas/{id:guid}/horarios-reagendamento")]
        public async Task<IActionResult> ObterHorariosReagendamento(
            Guid id,
            [FromServices] ReagendarConsultaUseCase useCase)
        {
            var horarios = await useCase.ObterHorariosAsync(id, porAdmin: true);
            if (horarios == null)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(horarios);
        }

        [HttpPost("/api/admin/consultas/{id:guid}/reagendar")]
        public async Task<IActionResult> ReagendarConsulta(
            Guid id,
            [FromBody] ReagendarConsultaAdminRequest request,
            [FromServices] ReagendarConsultaUseCase useCase)
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var resultado = await useCase.ExecutarAsync(id, request.NovaDataHora, adminEmail, porAdmin: true);
            if (!resultado.Encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(new
            {
                Mensagem = "Consulta reagendada com sucesso. O evento no Google Agenda e o paciente serão atualizados.",
                resultado.DataHoraAnterior,
                resultado.NovaDataHora,
                resultado.NovoFim,
                resultado.QuantidadeReagendamentos
            });
        }

        [HttpGet("/api/admin/consultas/pendentes")]
        public async Task<IActionResult> ListarConsultasPendentes(
            [FromServices] AlterarStatusPagamentoManualUseCase useCase)
        {
            var lista = await useCase.ListarPendentesAtivasAsync(_agenda.PsicologoId);
            return Ok(lista);
        }

        [HttpPost("/api/admin/consultas/{id:guid}/confirmar-pagamento")]
        public async Task<IActionResult> ConfirmarPagamentoManual(
            Guid id,
            [FromBody] ConfirmarPagamentoManualRequest request,
            [FromServices] AlterarStatusPagamentoManualUseCase useCase)
        {
            if (!Enum.TryParse<FormaPagamento>(request.FormaPagamento, true, out var forma)
                || !Enum.IsDefined(forma)
                || forma == FormaPagamento.NaoInformada)
                return BadRequest(new { Erro = "Forma de pagamento inválida." });

            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var resultado = await useCase.ConfirmarAsync(
                id,
                new ConfirmarPagamentoManualInput(
                    forma,
                    request.PagoEm,
                    request.Observacao,
                    request.NotificarEAgenda,
                    request.AplicarAoPacote),
                adminEmail);

            if (!resultado.Encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            var mensagem = resultado.QuantidadeAguardandoRemarcacao > 0
                ? $"Pagamento registrado ({resultado.QuantidadeConfirmada} confirmada(s), {resultado.QuantidadeAguardandoRemarcacao} aguardando remarcação por horário ocupado)."
                : resultado.QuantidadeConfirmada > 1
                    ? $"Pagamento confirmado manualmente para {resultado.QuantidadeConfirmada} sessões do pacote."
                    : "Pagamento confirmado manualmente com sucesso.";

            return Ok(new
            {
                Mensagem = mensagem,
                resultado.QuantidadeConfirmada,
                resultado.QuantidadeAguardandoRemarcacao,
                resultado.StatusFinal
            });
        }

        [HttpPost("/api/admin/consultas/{id:guid}/reverter-pagamento")]
        public async Task<IActionResult> ReverterPagamentoManual(
            Guid id,
            [FromBody] ReverterPagamentoManualRequest request,
            [FromServices] AlterarStatusPagamentoManualUseCase useCase)
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var resultado = await useCase.ReverterParaPendenteAsync(id, adminEmail, request.Motivo);
            if (!resultado.Encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(new
            {
                Mensagem = "Status revertido para pendente. O evento no Google Agenda será removido e o valor foi retirado do faturamento/Receita Saúde.",
                resultado.NovoExpiraEm
            });
        }

        [HttpPost("/api/admin/consultas/{id:guid}/estornar-passada")]
        public async Task<IActionResult> EstornarConsultaPassada(
            Guid id,
            [FromBody] ReverterPagamentoManualRequest request,
            [FromServices] AlterarStatusPagamentoManualUseCase useCase)
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.FindFirst("email")?.Value ?? "admin";
            var encontrada = await useCase.EstornarPassadaAsync(id, adminEmail, request.Motivo);
            if (!encontrada)
                return NotFound(new { Erro = "Consulta não encontrada." });

            return Ok(new
            {
                Mensagem = "Consulta estornada/cancelada e removida do faturamento/Receita Saúde."
            });
        }
    }
}
