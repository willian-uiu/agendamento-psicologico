using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AgendamentoPsicologico.Tests.Api
{
    public class StartupTests
    {
        // Ambiente "Testing" evita carregar appsettings.Development.json e user secrets da máquina
        private static WebApplicationFactory<Program> CriarFactory(string? webhookSecret, string connectionString, string? googleClientId = "client-id-teste") =>
            new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("GOOGLE_CLIENT_ID", googleClientId ?? "");
                builder.UseSetting("MercadoPago:WebhookSecret", webhookSecret ?? "");
                builder.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
                builder.UseSetting("Criptografia:ChaveAtual", "k1");
                builder.UseSetting("Criptografia:Chaves:k1", Convert.ToBase64String(new byte[32]));
            });

        // Porta 1 recusa a conexão na hora, simulando banco indisponível
        private const string BancoInacessivel = "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2";

        [Fact]
        public void Nao_sobe_sem_google_client_id()
        {
            using var factory = CriarFactory("segredo", BancoInacessivel, googleClientId: null);

            var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            Assert.Contains("GOOGLE_CLIENT_ID", ex.ToString());
        }

        [Fact]
        public void Nao_sobe_sem_webhook_secret()
        {
            using var factory = CriarFactory(null, BancoInacessivel);

            var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            Assert.Contains("MercadoPago:WebhookSecret", ex.ToString());
        }

        [Fact]
        public void Nao_sobe_se_a_inicializacao_do_banco_falhar()
        {
            using var factory = CriarFactory("segredo", BancoInacessivel);

            var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            Assert.Contains("Npgsql", ex.ToString());
        }
    }
}
