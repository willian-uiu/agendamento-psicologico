using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago
{
    // Validação do header x-signature conforme a doc do Mercado Pago (Webhooks > "Sem SDKs")
    public class ValidadorAssinaturaMercadoPago
    {
        private const string ChaveSecret = "MercadoPago:WebhookSecret";
        private const string ChaveTolerancia = "MercadoPago:WebhookToleranciaMinutos";

        private readonly IConfiguration _configuration;
        private readonly TimeProvider _relogio;

        public ValidadorAssinaturaMercadoPago(IConfiguration configuration, TimeProvider relogio)
        {
            _configuration = configuration;
            _relogio = relogio;
        }

        // Chamado no startup: sem o secret nenhum webhook seria aceito e os pagamentos nunca confirmariam
        public static void GarantirConfiguracao(IConfiguration configuration)
        {
            if (string.IsNullOrWhiteSpace(configuration[ChaveSecret]))
                throw new InvalidOperationException($"Webhook secret do Mercado Pago não configurado ('{ChaveSecret}').");
        }

        public bool Validar(string? dataId, string? signatureHeader, string? requestId)
        {
            var secret = _configuration[ChaveSecret];
            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException($"Webhook secret do Mercado Pago não configurado ('{ChaveSecret}').");

            if (string.IsNullOrEmpty(dataId) || string.IsNullOrEmpty(signatureHeader))
                return false;

            var partes = signatureHeader.Split(',').Select(p => p.Trim()).ToArray();
            var ts = partes.FirstOrDefault(p => p.StartsWith("ts="))?["ts=".Length..];
            var v1 = partes.FirstOrDefault(p => p.StartsWith("v1="))?["v1=".Length..];

            if (string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(v1) || !long.TryParse(ts, out var tsMillis))
                return false;

            if (!DentroDaTolerancia(tsMillis))
                return false;

            // A doc manda id em minúsculas e omitir do manifest o valor ausente
            var manifest = $"id:{dataId.ToLowerInvariant()};"
                + (string.IsNullOrEmpty(requestId) ? "" : $"request-id:{requestId};")
                + $"ts:{ts};";

            byte[] esperado;
            try
            {
                esperado = Convert.FromHexString(v1);
            }
            catch (FormatException)
            {
                return false;
            }

            var calculado = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest));

            // Comparação em tempo constante evita timing attack
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }

        // Opcional: o MP reenvia a cada 15 min sem confirmação e a doc não diz se o ts é renovado.
        // Uma janela curta poderia recusar reenvios legítimos e deixar o pagamento sem confirmar.
        private bool DentroDaTolerancia(long tsMillis)
        {
            if (!int.TryParse(_configuration[ChaveTolerancia], out var minutos) || minutos <= 0)
                return true;

            if (tsMillis < 0 || tsMillis > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
                return false;

            var enviadoEm = DateTimeOffset.FromUnixTimeMilliseconds(tsMillis);
            return (_relogio.GetUtcNow() - enviadoEm).Duration() <= TimeSpan.FromMinutes(minutos);
        }
    }
}
