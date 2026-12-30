using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

namespace AgendamentoPsicologico.Tests.Integracao
{
    // Um container Postgres por execução, com as migrations reais aplicadas (inclui btree_gist e a EXCLUDE).
    // Os testes isolam os dados usando um PsicologoId novo por teste, em vez de limpar tabelas.
    public class PostgresFixture : IAsyncLifetime
    {
        public const string ChaveLegada = "chave-legada-de-teste";

        private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:15-alpine").Build();

        public string ConnectionString => _container.GetConnectionString();

        public ProvedorCriptografia Criptografia { get; } = CriarCriptografia("k1", ("k1", NovaChave()));

        public async Task InitializeAsync()
        {
            await _container.StartAsync();
            await using var context = CriarContexto();
            await context.Database.MigrateAsync();
        }

        public Task DisposeAsync() => _container.DisposeAsync().AsTask();

        public ApplicationDbContext CriarContexto(ProvedorCriptografia? criptografia = null)
        {
            // O EF guarda o modelo (e o converter de criptografia dentro dele) em cache por service provider:
            // outro ProvedorCriptografia só vale com um service provider próprio, senão o primeiro é reutilizado
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(ConnectionString)
                .EnableServiceProviderCaching(criptografia == null)
                .Options;
            return new ApplicationDbContext(options, criptografia ?? Criptografia);
        }

        public static string NovaChave() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

        public static ProvedorCriptografia CriarCriptografia(string chaveAtual, params (string Id, string Base64)[] chaves) =>
            CriarCriptografia(chaveAtual, ChaveLegada, chaves);

        public static ProvedorCriptografia CriarCriptografia(string chaveAtual, string? chaveLegada, params (string Id, string Base64)[] chaves)
        {
            var valores = new Dictionary<string, string?>
            {
                ["Criptografia:ChaveAtual"] = chaveAtual,
                ["EncryptionKey"] = chaveLegada
            };
            foreach (var (id, base64) in chaves)
                valores[$"Criptografia:Chaves:{id}"] = base64;

            return new ProvedorCriptografia(new ConfigurationBuilder().AddInMemoryCollection(valores).Build());
        }
    }

    [CollectionDefinition(Nome)]
    public class PostgresCollection : ICollectionFixture<PostgresFixture>
    {
        public const string Nome = "Postgres";
    }
}
