using System.Net;
using System.Text;
using System.Text.Json;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago;
using Microsoft.Extensions.Configuration;

namespace AgendamentoPsicologico.Tests.Pagamentos
{
    public class MercadoPagoGatewayTests
    {
        private static MercadoPagoGateway CriarGateway(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            var httpClient = new HttpClient(new FakeHttpHandler(responder));
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["MercadoPago:AccessToken"] = "TEST-token" })
                .Build();
            return new MercadoPagoGateway(httpClient, config);
        }

        [Fact]
        public async Task GerarPix_envia_ordem_v1_orders_e_le_qrcode()
        {
            var consultaId = Guid.NewGuid();
            HttpRequestMessage? enviada = null;
            string? corpoEnviado = null;

            var gateway = CriarGateway(req =>
            {
                enviada = req;
                corpoEnviado = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                var json = """
                {
                  "id": "ORD01TEST123",
                  "status": "action_required",
                  "transactions": {
                    "payments": [
                      {
                        "id": "PAY01TEST123",
                        "payment_method": {
                          "id": "pix",
                          "type": "bank_transfer",
                          "qr_code": "000201pix-copia-e-cola",
                          "qr_code_base64": "iVBORw0KGgo="
                        }
                      }
                    ]
                  }
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            });

            var resposta = await gateway.GerarPixAsync(new GerarPixRequest(
                consultaId, 150.50m, "paciente@teste.local", "Maria", DateTime.UtcNow.AddMinutes(30)));

            Assert.Equal("https://api.mercadopago.com/v1/orders", enviada!.RequestUri!.ToString());
            Assert.Equal(consultaId.ToString(), enviada.Headers.GetValues("X-Idempotency-Key").Single());
            Assert.Equal("000201pix-copia-e-cola", resposta.QrCodeCopiaECola);
            Assert.Equal("iVBORw0KGgo=", resposta.QrCodeBase64);
            Assert.Equal("ORD01TEST123", resposta.TransacaoId);

            using var doc = JsonDocument.Parse(corpoEnviado!);
            var root = doc.RootElement;
            Assert.Equal("online", root.GetProperty("type").GetString());
            Assert.Equal("automatic", root.GetProperty("processing_mode").GetString());
            Assert.Equal("150.50", root.GetProperty("total_amount").GetString());
            Assert.Equal(consultaId.ToString(), root.GetProperty("external_reference").GetString());
            Assert.False(root.TryGetProperty("expiration_time", out _)); // Em automatic, expiration_time não pode ir na raiz

            var pagamento = root.GetProperty("transactions").GetProperty("payments")[0];
            Assert.Equal("150.50", pagamento.GetProperty("amount").GetString());
            Assert.Equal("pix", pagamento.GetProperty("payment_method").GetProperty("id").GetString());
            Assert.Equal("bank_transfer", pagamento.GetProperty("payment_method").GetProperty("type").GetString());
            Assert.StartsWith("PT", pagamento.GetProperty("expiration_time").GetString());
        }

        [Fact]
        public async Task ConsultarStatus_ordem_processada_e_acreditada_retorna_aprovado_com_valor_e_moeda()
        {
            var consultaId = Guid.NewGuid().ToString();
            HttpRequestMessage? enviada = null;

            var gateway = CriarGateway(req =>
            {
                enviada = req;
                var json = $$"""
                {
                  "id": "ORD01TEST123",
                  "status": "processed",
                  "status_detail": "accredited",
                  "external_reference": "{{consultaId}}",
                  "total_amount": "150.00",
                  "total_paid_amount": "150.00",
                  "currency": "BRL"
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            });

            var status = await gateway.ConsultarStatusAsync("ORD01TEST123");

            Assert.Equal("https://api.mercadopago.com/v1/orders/ORD01TEST123", enviada!.RequestUri!.ToString());
            Assert.True(status.Aprovado);
            Assert.Equal(consultaId, status.ConsultaId);
            Assert.Equal(150.00m, status.ValorPago);
            Assert.Equal("BRL", status.Moeda);
        }

        [Fact]
        public async Task ConsultarStatus_ordem_aguardando_transferencia_nao_esta_aprovada()
        {
            var gateway = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"ORD01","status":"action_required","status_detail":"waiting_transfer","external_reference":"abc","currency":"BRL"}""", Encoding.UTF8, "application/json")
            });

            var status = await gateway.ConsultarStatusAsync("ORD01");

            Assert.False(status.Aprovado);
        }

        [Fact]
        public async Task ConsultarStatus_404_retorna_nao_aprovado_e_500_lanca_excecao_para_retry()
        {
            var gateway404 = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
            Assert.False((await gateway404.ConsultarStatusAsync("ORD-INEXISTENTE")).Aprovado);

            var gateway500 = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
            await Assert.ThrowsAsync<HttpRequestException>(() => gateway500.ConsultarStatusAsync("ORD01"));
        }

        [Fact]
        public async Task PagarComCartao_aprovado_envia_ordem_credit_card_com_cpf_parcelas_e_idempotency_por_tentativa()
        {
            var consultaId = Guid.NewGuid();
            var tentativaId = Guid.NewGuid();
            HttpRequestMessage? enviada = null;
            string? corpoEnviado = null;

            var gateway = CriarGateway(req =>
            {
                enviada = req;
                corpoEnviado = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                var json = $$"""
                {
                  "id": "ORD01CARD999",
                  "status": "processed",
                  "status_detail": "accredited",
                  "external_reference": "{{consultaId}}",
                  "total_amount": "150.00",
                  "total_paid_amount": "150.00",
                  "currency": "BRL",
                  "transactions": {
                    "payments": [
                      {
                        "id": "PAY01CARD",
                        "status": "processed",
                        "status_detail": "accredited",
                        "payment_method": {
                          "id": "visa",
                          "type": "credit_card",
                          "installments": 3
                        }
                      }
                    ]
                  }
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            });

            var res = await gateway.PagarComCartaoAsync(new PagarCartaoRequest(
                consultaId, tentativaId, 150.00m, "tok_abc123", "visa", 3, "310",
                "paciente@teste.local", "Maria", "12345678909"));

            Assert.Equal(ResultadoPagamentoCartao.Aprovado, res.Resultado);
            Assert.Equal("ORD01CARD999", res.TransacaoId);
            Assert.Equal(150.00m, res.ValorPago);
            Assert.Equal("BRL", res.Moeda);
            Assert.Equal(3, res.Parcelas);
            Assert.Equal($"{consultaId}-card-{tentativaId:N}", enviada!.Headers.GetValues("X-Idempotency-Key").Single());

            using var doc = JsonDocument.Parse(corpoEnviado!);
            var root = doc.RootElement;
            Assert.Equal("150.00", root.GetProperty("total_amount").GetString());
            Assert.Equal("CPF", root.GetProperty("payer").GetProperty("identification").GetProperty("type").GetString());
            Assert.Equal("12345678909", root.GetProperty("payer").GetProperty("identification").GetProperty("number").GetString());

            var pm = root.GetProperty("transactions").GetProperty("payments")[0].GetProperty("payment_method");
            Assert.Equal("visa", pm.GetProperty("id").GetString());
            Assert.Equal("credit_card", pm.GetProperty("type").GetString());
            Assert.Equal("tok_abc123", pm.GetProperty("token").GetString());
            Assert.Equal(3, pm.GetProperty("installments").GetInt32());
            Assert.False(pm.TryGetProperty("issuer_id", out _));
        }

        [Fact]
        public async Task PagarComCartao_em_analise_retorna_EmAnalise()
        {
            var gateway = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"id":"ORD01REV","status":"processing","status_detail":"in_process","currency":"BRL"}""", Encoding.UTF8, "application/json")
            });

            var res = await gateway.PagarComCartaoAsync(new PagarCartaoRequest(
                Guid.NewGuid(), Guid.NewGuid(), 150m, "tok_rev", "master", 2, null, "p@t.local", "Ana", "12345678909"));

            Assert.Equal(ResultadoPagamentoCartao.EmAnalise, res.Resultado);
            Assert.Equal("ORD01REV", res.TransacaoId);
        }

        [Fact]
        public async Task PagarComCartao_recusado_traduz_motivo_e_http_400_nao_estoura_500()
        {
            var gatewayRecusado = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"id":"ORD01FAIL","status":"failed","transactions":{"payments":[{"status":"failed","status_detail":"cc_rejected_insufficient_amount"}]}}""", Encoding.UTF8, "application/json")
            });

            var res = await gatewayRecusado.PagarComCartaoAsync(new PagarCartaoRequest(
                Guid.NewGuid(), Guid.NewGuid(), 150m, "tok_fail", "visa", 1, null, "p@t.local", "Ana", "12345678909"));

            Assert.Equal(ResultadoPagamentoCartao.Recusado, res.Resultado);
            Assert.Contains("Saldo ou limite insuficiente", res.Mensagem);

            var gateway400 = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"errors":[{"code":"invalid_card_token","message":"invalid token"}]}""", Encoding.UTF8, "application/json")
            });
            var res400 = await gateway400.PagarComCartaoAsync(new PagarCartaoRequest(
                Guid.NewGuid(), Guid.NewGuid(), 150m, "tok_old", "visa", 1, null, "p@t.local", "Ana", "12345678909"));

            Assert.Equal(ResultadoPagamentoCartao.Recusado, res400.Resultado);
            Assert.Contains("expiraram", res400.Mensagem);

            var gateway500 = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
            await Assert.ThrowsAsync<HttpRequestException>(() => gateway500.PagarComCartaoAsync(new PagarCartaoRequest(
                Guid.NewGuid(), Guid.NewGuid(), 150m, "tok_500", "visa", 1, null, "p@t.local", "Ana", "12345678909")));
        }

        [Fact]
        public async Task ConsultarStatus_extrai_forma_pagamento_cartao_e_parcelas()
        {
            var consultaId = Guid.NewGuid().ToString();
            var gateway = CriarGateway(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""
                {
                  "id": "ORD01CARD",
                  "status": "processed",
                  "status_detail": "accredited",
                  "external_reference": "{{consultaId}}",
                  "total_paid_amount": "540.00",
                  "currency": "BRL",
                  "transactions": {
                    "payments": [
                      { "status": "processed", "payment_method": { "id": "master", "type": "credit_card", "installments": 4 } }
                    ]
                  }
                }
                """, Encoding.UTF8, "application/json")
            });

            var status = await gateway.ConsultarStatusAsync("ORD01CARD");

            Assert.True(status.Aprovado);
            Assert.Equal("credit_card", status.FormaPagamento);
            Assert.Equal(4, status.Parcelas);
        }

        private sealed class FakeHttpHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(_responder(request));
        }
    }
}
