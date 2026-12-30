using System.Security.Cryptography;
using System.Text;
using AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago;
using Microsoft.Extensions.Configuration;

namespace AgendamentoPsicologico.Tests.Pagamentos
{
    public class ValidadorAssinaturaMercadoPagoTests
    {
        private const string Secret = "segredo-de-teste";
        private static readonly DateTimeOffset Agora = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        private static readonly string TsAgora = Agora.ToUnixTimeMilliseconds().ToString();

        private static ValidadorAssinaturaMercadoPago CriarValidador(string? secret = Secret, int? toleranciaMinutos = null)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:WebhookSecret"] = secret,
                    ["MercadoPago:WebhookToleranciaMinutos"] = toleranciaMinutos?.ToString()
                })
                .Build();
            return new ValidadorAssinaturaMercadoPago(configuration, new RelogioFixo(Agora));
        }

        private static string Assinar(string manifest, string secret = Secret) =>
            Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();

        private static string Header(string ts, string v1) => $"ts={ts},v1={v1}";

        [Fact]
        public void Aceita_assinatura_valida()
        {
            var v1 = Assinar($"id:123456;request-id:req-1;ts:{TsAgora};");

            Assert.True(CriarValidador().Validar("123456", Header(TsAgora, v1), "req-1"));
        }

        [Fact]
        public void Recusa_assinatura_de_outro_pagamento()
        {
            var v1 = Assinar($"id:123456;request-id:req-1;ts:{TsAgora};");

            Assert.False(CriarValidador().Validar("999999", Header(TsAgora, v1), "req-1"));
        }

        [Fact]
        public void Recusa_assinatura_com_outro_secret()
        {
            var v1 = Assinar($"id:123456;request-id:req-1;ts:{TsAgora};", "outro-segredo");

            Assert.False(CriarValidador().Validar("123456", Header(TsAgora, v1), "req-1"));
        }

        [Fact]
        public void Usa_id_em_minusculas_no_manifest()
        {
            var v1 = Assinar($"id:ord01jq4s4ky8hwq6na5pxb65b3d3;request-id:req-1;ts:{TsAgora};");

            Assert.True(CriarValidador().Validar("ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", Header(TsAgora, v1), "req-1"));
        }

        [Fact]
        public void Omite_request_id_ausente_do_manifest()
        {
            var v1 = Assinar($"id:123456;ts:{TsAgora};");

            Assert.True(CriarValidador().Validar("123456", Header(TsAgora, v1), null));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("v1=abc")]
        [InlineData("ts=123")]
        [InlineData("ts=abc,v1=00")]
        [InlineData("ts=123,v1=nao-e-hex")]
        public void Recusa_header_malformado(string? header)
        {
            Assert.False(CriarValidador().Validar("123456", header, "req-1"));
        }

        [Fact]
        public void Recusa_id_ausente()
        {
            var v1 = Assinar($"id:;request-id:req-1;ts:{TsAgora};");

            Assert.False(CriarValidador().Validar(null, Header(TsAgora, v1), "req-1"));
        }

        [Fact]
        public void Sem_tolerancia_configurada_aceita_ts_antigo()
        {
            var ts = Agora.AddHours(-2).ToUnixTimeMilliseconds().ToString();
            var v1 = Assinar($"id:123456;request-id:req-1;ts:{ts};");

            Assert.True(CriarValidador().Validar("123456", Header(ts, v1), "req-1"));
        }

        [Fact]
        public void Com_tolerancia_recusa_ts_fora_da_janela()
        {
            var ts = Agora.AddMinutes(-6).ToUnixTimeMilliseconds().ToString();
            var v1 = Assinar($"id:123456;request-id:req-1;ts:{ts};");

            Assert.False(CriarValidador(toleranciaMinutos: 5).Validar("123456", Header(ts, v1), "req-1"));
        }

        [Fact]
        public void Com_tolerancia_aceita_ts_dentro_da_janela()
        {
            var ts = Agora.AddMinutes(-4).ToUnixTimeMilliseconds().ToString();
            var v1 = Assinar($"id:123456;request-id:req-1;ts:{ts};");

            Assert.True(CriarValidador(toleranciaMinutos: 5).Validar("123456", Header(ts, v1), "req-1"));
        }

        [Fact]
        public void Secret_ausente_lanca_excecao()
        {
            Assert.Throws<InvalidOperationException>(() => CriarValidador(secret: null).Validar("123456", "ts=1,v1=00", "req-1"));
        }

        private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => agora;
        }
    }
}
