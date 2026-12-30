using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago
{
    // Integração com a Mercado Pago Orders API (/v1/orders) para Checkout Transparente (Pix e Cartão de Crédito)
    public class MercadoPagoGateway : IGatewayPagamento
    {
        private const string UrlOrdens = "https://api.mercadopago.com/v1/orders";

        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<MercadoPagoGateway>? _logger;

        public MercadoPagoGateway(HttpClient httpClient, IConfiguration configuration, ILogger<MercadoPagoGateway>? logger = null)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _logger = logger;
        }

        private string AccessToken => _configuration["MercadoPago:AccessToken"] is { Length: > 0 } token
            ? token
            : throw new InvalidOperationException("AccessToken do Mercado Pago não configurado ('MercadoPago:AccessToken').");

        public async Task<GerarPixResponse> GerarPixAsync(GerarPixRequest request)
        {
            var valorFormatado = request.Valor.ToString("0.00", CultureInfo.InvariantCulture);
            var expiracaoIso = FormatarExpiracaoIso8601(request.DataExpiracao, DateTime.UtcNow);

            var payload = new
            {
                type = "online",
                processing_mode = "automatic",
                total_amount = valorFormatado,
                description = $"Consulta Psicológica - ID {request.ConsultaId}",
                external_reference = request.ConsultaId.ToString(),
                payer = new
                {
                    email = request.EmailPaciente,
                    first_name = request.NomePaciente
                },
                transactions = new
                {
                    payments = new[]
                    {
                        new
                        {
                            amount = valorFormatado,
                            expiration_time = expiracaoIso,
                            payment_method = new
                            {
                                id = "pix",
                                type = "bank_transfer"
                            }
                        }
                    }
                }
            };

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, UrlOrdens)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            // A chave de idempotência do Pix é a consulta/pacote: repetir o pedido devolve o mesmo QR Code
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
            httpRequest.Headers.Add("X-Idempotency-Key", request.ConsultaId.ToString());

            var response = await _httpClient.SendAsync(httpRequest);
            response.EnsureSuccessStatusCode();

            using var jsonDoc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = jsonDoc.RootElement;
            var paymentMethod = root.GetProperty("transactions")
                .GetProperty("payments")[0]
                .GetProperty("payment_method");

            return new GerarPixResponse(
                paymentMethod.GetProperty("qr_code").GetString() ?? string.Empty,
                paymentMethod.GetProperty("qr_code_base64").GetString() ?? string.Empty,
                root.GetProperty("id").GetString() ?? string.Empty);
        }

        public async Task<PagarCartaoResponse> PagarComCartaoAsync(PagarCartaoRequest request)
        {
            var valorFormatado = request.Valor.ToString("0.00", CultureInfo.InvariantCulture);

            // A Orders API (/v1/orders) resolve o emissor pelo token/BIN e rejeita issuer_id em payment_method (unsupported_properties)
            var payload = new
            {
                type = "online",
                processing_mode = "automatic",
                total_amount = valorFormatado,
                description = $"Consulta Psicológica - ID {request.ReferenciaId}",
                external_reference = request.ReferenciaId.ToString(),
                payer = new
                {
                    email = request.EmailPagador,
                    first_name = request.NomePagador,
                    identification = new
                    {
                        type = "CPF",
                        number = request.CpfPagador
                    }
                },
                transactions = new
                {
                    payments = new[]
                    {
                        new
                        {
                            amount = valorFormatado,
                            payment_method = new
                            {
                                id = request.PaymentMethodId,
                                type = "credit_card",
                                token = request.TokenCartao,
                                installments = request.Parcelas
                            }
                        }
                    }
                }
            };

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, UrlOrdens)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            // Chave por tentativa: permite retentar outro cartão ou alternar para Pix se a primeira tentativa for recusada
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
            httpRequest.Headers.Add("X-Idempotency-Key", $"{request.ReferenciaId}-card-{request.TentativaId:N}");

            var response = await _httpClient.SendAsync(httpRequest);
            var body = await response.Content.ReadAsStringAsync();

            // 5xx/429 continuam propagando exceção; 400/422 com erro de cartão do emissor vira Recusado amigável
            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.Unauthorized)
                response.EnsureSuccessStatusCode();

            if (!response.IsSuccessStatusCode)
            {
                _logger?.LogWarning(
                    "Mercado Pago Orders API retornou HTTP {StatusCode} para referência {ReferenciaId}: {Body}",
                    (int)response.StatusCode,
                    request.ReferenciaId,
                    body);

                var detailErro = ExtrairDetalheErro(body);
                return new PagarCartaoResponse(
                    ResultadoPagamentoCartao.Recusado,
                    string.Empty,
                    "failed",
                    detailErro,
                    TraduzirMotivoRecusa(detailErro),
                    Parcelas: request.Parcelas);
            }

            using var jsonDoc = JsonDocument.Parse(body);
            var root = jsonDoc.RootElement;

            var orderId = root.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            var status = root.TryGetProperty("status", out var stEl) ? stEl.GetString() ?? string.Empty : string.Empty;
            var statusDetail = root.TryGetProperty("status_detail", out var detEl) ? detEl.GetString() : null;

            // Tenta detalhar a partir do primeiro pagamento da ordem quando presente
            if (root.TryGetProperty("transactions", out var tx)
                && tx.TryGetProperty("payments", out var payments)
                && payments.ValueKind == JsonValueKind.Array
                && payments.GetArrayLength() > 0)
            {
                var p0 = payments[0];
                if (p0.TryGetProperty("status_detail", out var pDet) && !string.IsNullOrWhiteSpace(pDet.GetString()))
                    statusDetail = pDet.GetString();
                if (string.IsNullOrWhiteSpace(status) && p0.TryGetProperty("status", out var pSt))
                    status = pSt.GetString() ?? string.Empty;
            }

            var valorPago = LerDecimal(root, "total_paid_amount") ?? SomarPagamentosProcessados(root) ?? LerDecimal(root, "total_amount");
            var moeda = root.TryGetProperty("currency", out var moedaEl) ? moedaEl.GetString() : "BRL";

            if (EhAprovado(status, statusDetail))
            {
                return new PagarCartaoResponse(
                    ResultadoPagamentoCartao.Aprovado,
                    orderId,
                    status,
                    statusDetail,
                    "Pagamento aprovado no cartão de crédito.",
                    valorPago,
                    moeda,
                    request.Parcelas);
            }

            if (EhEmAnalise(status, statusDetail))
            {
                return new PagarCartaoResponse(
                    ResultadoPagamentoCartao.EmAnalise,
                    orderId,
                    status,
                    statusDetail,
                    "Seu pagamento está em análise pela operadora do cartão. Assim que aprovado, você receberá a confirmação por e-mail.",
                    valorPago,
                    moeda,
                    request.Parcelas);
            }

            return new PagarCartaoResponse(
                ResultadoPagamentoCartao.Recusado,
                orderId,
                status,
                statusDetail,
                TraduzirMotivoRecusa(statusDetail),
                valorPago,
                moeda,
                request.Parcelas);
        }

        public async Task<StatusPagamento> ConsultarStatusAsync(string orderId)
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, $"{UrlOrdens}/{Uri.EscapeDataString(orderId)}");
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);

            var response = await _httpClient.SendAsync(httpRequest);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new StatusPagamento(false, string.Empty);

            // Falhas transitórias (5xx/429) ou erro de autenticação lançam exceção para que o webhook
            // responda 500 e o Mercado Pago reenvie a notificação em vez de descartar o pagamento silenciosamente
            response.EnsureSuccessStatusCode();

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;

            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() : null;
            var statusDetail = root.TryGetProperty("status_detail", out var detailEl) ? detailEl.GetString() : null;
            var aprovado = EhAprovado(status, statusDetail);

            var consultaId = root.TryGetProperty("external_reference", out var referencia) ? referencia.GetString() ?? string.Empty : string.Empty;
            var valorPago = LerDecimal(root, "total_paid_amount") ?? SomarPagamentosProcessados(root);
            var moeda = root.TryGetProperty("currency", out var moedaEl) ? moedaEl.GetString() : null;
            var (formaPagamento, parcelas) = LerMetodoPagamento(root);

            return new StatusPagamento(aprovado, consultaId, valorPago, moeda, formaPagamento, parcelas);
        }

        private static bool EhAprovado(string? status, string? statusDetail) =>
            string.Equals(status, "processed", StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(statusDetail) || string.Equals(statusDetail, "accredited", StringComparison.OrdinalIgnoreCase));

        private static bool EhEmAnalise(string? status, string? statusDetail) =>
            string.Equals(status, "processing", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "in_process", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "action_required", StringComparison.OrdinalIgnoreCase)
            || string.Equals(statusDetail, "in_process", StringComparison.OrdinalIgnoreCase)
            || string.Equals(statusDetail, "pending_review_manual", StringComparison.OrdinalIgnoreCase)
            || string.Equals(statusDetail, "pending_contingency", StringComparison.OrdinalIgnoreCase);

        private static string TraduzirMotivoRecusa(string? statusDetail) =>
            (statusDetail ?? string.Empty).ToLowerInvariant() switch
            {
                "cc_rejected_insufficient_amount" or "insufficient_amount" =>
                    "Saldo ou limite insuficiente no cartão. Tente outro cartão ou pague via Pix.",
                "cc_rejected_bad_filled_security_code" or "bad_filled_security_code" =>
                    "Código de segurança (CVV) inválido. Confira os dados e tente novamente.",
                "cc_rejected_bad_filled_date" or "bad_filled_date" =>
                    "Data de validade do cartão inválida. Confira e tente novamente.",
                "cc_rejected_bad_filled_card_number" or "bad_filled_card_data" or "bad_filled_other" =>
                    "Dados do cartão incorretos. Verifique o número, validade e CVV e tente novamente.",
                "cc_rejected_call_for_authorize" or "call_for_authorize" =>
                    "O banco emissor exige autorização para esta compra. Entre em contato com o banco ou tente outro meio de pagamento.",
                "cc_rejected_card_disabled" or "card_disabled" =>
                    "Este cartão não está habilitado para compras online. Ative-o no app do banco ou escolha Pix.",
                "cc_rejected_high_risk" or "high_risk" =>
                    "Pagamento não aprovado pela análise de segurança. Tente outro cartão ou pague via Pix.",
                "invalid_card_token" =>
                    "Os dados do cartão expiraram antes do envio. Preencha novamente e tente de novo.",
                "cc_rejected_duplicated_payment" or "duplicated_payment" =>
                    "Já existe um pagamento recente com o mesmo valor neste cartão. Aguarde alguns instantes ou use outro cartão.",
                _ =>
                    "Pagamento não aprovado pela operadora do cartão. Você pode tentar outro cartão ou pagar via Pix — seu horário continua reservado."
            };

        private static string? ExtrairDetalheErro(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Array && errs.GetArrayLength() > 0)
                {
                    var e0 = errs[0];
                    if (e0.TryGetProperty("code", out var code)) return code.GetString();
                    if (e0.TryGetProperty("message", out var msg)) return msg.GetString();
                }
                if (root.TryGetProperty("status_detail", out var sd)) return sd.GetString();
                if (root.TryGetProperty("message", out var m)) return m.GetString();
            }
            catch
            {
                // Ignora body não-JSON
            }
            return null;
        }

        private static (string? FormaPagamento, int? Parcelas) LerMetodoPagamento(JsonElement root)
        {
            if (!root.TryGetProperty("transactions", out var tx)
                || !tx.TryGetProperty("payments", out var payments)
                || payments.ValueKind != JsonValueKind.Array
                || payments.GetArrayLength() == 0)
                return (null, null);

            var p0 = payments[0];
            if (!p0.TryGetProperty("payment_method", out var pm))
                return (null, null);

            var type = pm.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
            var id = pm.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            int? parcelas = pm.TryGetProperty("installments", out var instEl) && instEl.TryGetInt32(out var n) ? n : null;

            if (string.Equals(type, "credit_card", StringComparison.OrdinalIgnoreCase))
                return ("credit_card", parcelas);
            if (string.Equals(id, "pix", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type, "bank_transfer", StringComparison.OrdinalIgnoreCase))
                return ("pix", null);

            return (type ?? id, parcelas);
        }

        private static string FormatarExpiracaoIso8601(DateTime dataExpiracaoUtc, DateTime agoraUtc)
        {
            var minutosRestantes = (int)Math.Ceiling((dataExpiracaoUtc.ToUniversalTime() - agoraUtc).TotalMinutes);
            var minutos = Math.Clamp(minutosRestantes, 15, 43_200);
            return $"PT{minutos}M";
        }

        private static decimal? LerDecimal(JsonElement elemento, string propriedade)
        {
            if (!elemento.TryGetProperty(propriedade, out var prop))
                return null;

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var numero))
                return numero;

            if (prop.ValueKind == JsonValueKind.String
                && decimal.TryParse(prop.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var texto))
                return texto;

            return null;
        }

        private static decimal? SomarPagamentosProcessados(JsonElement root)
        {
            if (!root.TryGetProperty("transactions", out var tx)
                || !tx.TryGetProperty("payments", out var payments)
                || payments.ValueKind != JsonValueKind.Array)
                return null;

            decimal total = 0m;
            var encontrou = false;
            foreach (var p in payments.EnumerateArray())
            {
                if (p.TryGetProperty("status", out var st)
                    && string.Equals(st.GetString(), "processed", StringComparison.OrdinalIgnoreCase))
                {
                    var pago = LerDecimal(p, "paid_amount") ?? LerDecimal(p, "amount");
                    if (pago.HasValue)
                    {
                        total += pago.Value;
                        encontrou = true;
                    }
                }
            }

            return encontrou ? total : null;
        }
    }
}
