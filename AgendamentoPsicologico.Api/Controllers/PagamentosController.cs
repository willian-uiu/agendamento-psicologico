using Microsoft.AspNetCore.Mvc;
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Application.UseCases;
using AgendamentoPsicologico.Pagamentos.Application.Interfaces;
using AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class PagamentosController : ControllerBase
    {
        private readonly ValidadorAssinaturaMercadoPago _validadorAssinatura;
        private readonly IConsultarPagamentoUseCase _consultarPagamentoUseCase;
        private readonly IGerarCobrancaPixUseCase _gerarCobrancaPixUseCase;
        private readonly IPagarComCartaoUseCase _pagarComCartaoUseCase;
        private readonly ConfirmarPagamentoUseCase _confirmarPagamentoUseCase;
        private readonly IConsultaRepository _consultaRepository;
        private readonly IPacienteRepository _pacienteRepository;
        private readonly ILogger<PagamentosController> _logger;

        public PagamentosController(
            ValidadorAssinaturaMercadoPago validadorAssinatura,
            IConsultarPagamentoUseCase consultarPagamentoUseCase,
            IGerarCobrancaPixUseCase gerarCobrancaPixUseCase,
            IPagarComCartaoUseCase pagarComCartaoUseCase,
            ConfirmarPagamentoUseCase confirmarPagamentoUseCase,
            IConsultaRepository consultaRepository,
            IPacienteRepository pacienteRepository,
            ILogger<PagamentosController> logger)
        {
            _validadorAssinatura = validadorAssinatura;
            _consultarPagamentoUseCase = consultarPagamentoUseCase;
            _gerarCobrancaPixUseCase = gerarCobrancaPixUseCase;
            _pagarComCartaoUseCase = pagarComCartaoUseCase;
            _confirmarPagamentoUseCase = confirmarPagamentoUseCase;
            _consultaRepository = consultaRepository;
            _pacienteRepository = pacienteRepository;
            _logger = logger;
        }

        // Record usado apenas para desserializar o que vem do front (só precisamos do ID da consulta ou do pacote)
        public record FrontendPixRequest(Guid? ConsultaId, Guid? PacoteId);

        public record FrontendCartaoRequest(
            Guid? ConsultaId,
            Guid? PacoteId,
            [Required] string TokenCartao,
            [Required] string PaymentMethodId,
            [Range(1, 12)] int Parcelas,
            string? IssuerId,
            string? EmailPagador,
            string? CpfPagador);

        [HttpPost("pix")]
        [EnableRateLimiting("Pix")]
        public async Task<IActionResult> GerarPix([FromBody] FrontendPixRequest frontendRequest)
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized();
            var agora = DateTime.UtcNow;

            var alvo = await ResolverAlvoPagamentoAsync(frontendRequest.ConsultaId, frontendRequest.PacoteId, pacienteId, agora);
            if (alvo.ErroResultado != null)
                return alvo.ErroResultado;

            var secureRequest = new GerarPixRequest(
                alvo.ReferenciaId,
                alvo.ValorReal,
                alvo.EmailPaciente,
                alvo.NomePaciente,
                alvo.ExpiraEm);

            var response = await _gerarCobrancaPixUseCase.ExecutarAsync(secureRequest);
            return Ok(response);
        }

        [HttpPost("cartao")]
        [EnableRateLimiting("Pix")]
        public async Task<IActionResult> PagarComCartao([FromBody] FrontendCartaoRequest frontendRequest)
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized();
            var agora = DateTime.UtcNow;

            var alvo = await ResolverAlvoPagamentoAsync(frontendRequest.ConsultaId, frontendRequest.PacoteId, pacienteId, agora);
            if (alvo.ErroResultado != null)
                return alvo.ErroResultado;

            var cpfInformado = new string((frontendRequest.CpfPagador ?? string.Empty).Where(char.IsDigit).ToArray());
            if (cpfInformado.Length != 11)
            {
                var paciente = await _pacienteRepository.ObterPorIdAsync(pacienteId);
                cpfInformado = new string((paciente?.CPF ?? string.Empty).Where(char.IsDigit).ToArray());
            }

            if (cpfInformado.Length != 11)
                throw new DomainValidationException("Informe um CPF válido para o pagamento com cartão.");

            var emailPagador = !string.IsNullOrWhiteSpace(frontendRequest.EmailPagador)
                ? frontendRequest.EmailPagador.Trim()
                : alvo.EmailPaciente;

            var cartaoRequest = new PagarCartaoRequest(
                ReferenciaId: alvo.ReferenciaId,
                TentativaId: Guid.NewGuid(),
                Valor: alvo.ValorReal,
                TokenCartao: frontendRequest.TokenCartao,
                PaymentMethodId: frontendRequest.PaymentMethodId,
                Parcelas: frontendRequest.Parcelas,
                IssuerId: frontendRequest.IssuerId,
                EmailPagador: emailPagador,
                NomePagador: alvo.NomePaciente,
                CpfPagador: cpfInformado);

            var resultado = await _pagarComCartaoUseCase.ExecutarAsync(cartaoRequest);

            if (resultado.Resultado == ResultadoPagamentoCartao.Aprovado)
            {
                var confirmacao = await _confirmarPagamentoUseCase.ExecutarAsync(
                    alvo.ReferenciaId,
                    resultado.ValorPago ?? alvo.ValorReal,
                    resultado.Moeda ?? "BRL",
                    FormaPagamento.CartaoCredito,
                    resultado.Parcelas);

                return Ok(new
                {
                    Aprovado = true,
                    Status = "aprovado",
                    ResultadoConfirmacao = confirmacao.ToString(),
                    resultado.TransacaoId,
                    resultado.Parcelas,
                    resultado.Mensagem
                });
            }

            if (resultado.Resultado == ResultadoPagamentoCartao.EmAnalise)
            {
                return Accepted(new
                {
                    Aprovado = false,
                    Status = "em_analise",
                    resultado.TransacaoId,
                    resultado.Parcelas,
                    resultado.Mensagem
                });
            }

            return UnprocessableEntity(new
            {
                Aprovado = false,
                Status = "recusado",
                resultado.StatusDetail,
                Erro = resultado.Mensagem,
                resultado.Mensagem
            });
        }

        [HttpPost("webhook")]
        [AllowAnonymous] // O Mercado Pago não tem nosso JWT, então o webhook deve ser anônimo
        [EnableRateLimiting("Webhook")] // Limite permissivo por IP contra flood, sem bloquear notificações legítimas
        public async Task<IActionResult> ReceberNotificacao(
            [FromQuery(Name = "data.id")] string? dataIdQuery,
            [FromHeader(Name = "x-signature")] string? signatureHeader,
            [FromHeader(Name = "x-request-id")] string? requestId)
        {
            var pagamentoId = dataIdQuery;
            if (string.IsNullOrEmpty(pagamentoId))
                return BadRequest(new { Erro = "ID de pagamento não encontrado na notificação." });

            if (!_validadorAssinatura.Validar(pagamentoId, signatureHeader, requestId))
                return Unauthorized(new { Erro = "Assinatura digital inválida ou forjada." });

            var resultado = await _consultarPagamentoUseCase.ConsultarStatusAsync(pagamentoId);

            if (resultado.Aprovado)
            {
                if (resultado.ValorPago is not { } valorPago || string.IsNullOrWhiteSpace(resultado.Moeda))
                {
                    _logger.LogWarning("Webhook aprovado sem transaction_amount ou currency_id para o pagamento {PagamentoId}.", pagamentoId);
                    return BadRequest(new { Erro = "Dados financeiros do pagamento ausentes na resposta do provedor." });
                }

                if (Guid.TryParse(resultado.ConsultaId, out var consultaId))
                {
                    var forma = string.Equals(resultado.FormaPagamento, "credit_card", StringComparison.OrdinalIgnoreCase)
                        ? FormaPagamento.CartaoCredito
                        : FormaPagamento.Pix;
                    await _confirmarPagamentoUseCase.ExecutarAsync(consultaId, valorPago, resultado.Moeda, forma, resultado.Parcelas);
                }
            }

            return Ok(new { Mensagem = "Webhook processado com sucesso." });
        }

        private async Task<(IActionResult? ErroResultado, Guid ReferenciaId, decimal ValorReal, string EmailPaciente, string NomePaciente, DateTime ExpiraEm)>
            ResolverAlvoPagamentoAsync(Guid? consultaIdOpt, Guid? pacoteIdOpt, Guid pacienteId, DateTime agora)
        {
            if (pacoteIdOpt is { } pacoteId && pacoteId != Guid.Empty)
            {
                var consultas = await _consultaRepository.ObterPorPacoteIdAsync(pacoteId);

                if (consultas.Count == 0 || !consultas.All(c => c.PacienteId == pacienteId))
                    return (NotFound(new { Erro = "Pacote não encontrado." }), default, 0, string.Empty, string.Empty, default);

                if (consultas.Any(c => c.Status != StatusConsulta.Pendente || c.PendenteVencida(agora)))
                    throw new DomainValidationException("Este pacote não está aguardando pagamento.");

                var primeira = consultas[0];
                return (null, pacoteId, consultas.Sum(c => c.Valor), primeira.EmailPaciente, primeira.NomePaciente, consultas.Min(c => c.ExpiraEm));
            }

            if (consultaIdOpt is not { } consultaId || consultaId == Guid.Empty)
                return (BadRequest(new { Erro = "Informe consultaId ou pacoteId para processar o pagamento." }), default, 0, string.Empty, string.Empty, default);

            var consulta = await _consultaRepository.ObterPorIdAsync(consultaId);
            if (consulta == null || consulta.PacienteId != pacienteId)
                return (NotFound(new { Erro = "Consulta não encontrada." }), default, 0, string.Empty, string.Empty, default);

            if (consulta.PacoteId.HasValue)
                throw new DomainValidationException("Esta consulta faz parte de um pacote. Realize o pagamento pelo pacote completo.");

            if (consulta.Status != StatusConsulta.Pendente || consulta.PendenteVencida(agora))
                throw new DomainValidationException("Esta consulta não está aguardando pagamento.");

            return (null, consulta.Id, consulta.Valor, consulta.EmailPaciente, consulta.NomePaciente, consulta.ExpiraEm);
        }
    }
}
