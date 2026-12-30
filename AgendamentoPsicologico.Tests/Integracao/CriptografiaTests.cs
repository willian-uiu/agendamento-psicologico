using System.Security.Cryptography;
using System.Text;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgendamentoPsicologico.Tests.Integracao
{
    public class ProvedorCriptografiaTests
    {
        private static readonly string ChaveK1 = PostgresFixture.NovaChave();
        private static readonly string ChaveK2 = PostgresFixture.NovaChave();

        private const string Texto = "Paciente relata ansiedade — sessão 3. Acentuação: ção, ü, 日本";

        [Fact]
        public void Ida_e_volta_preserva_o_texto_e_grava_no_formato_v2()
        {
            var provedor = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));

            var cifrado = provedor.Criptografar(Texto);

            Assert.StartsWith("v2:k1:", cifrado);
            Assert.DoesNotContain("ansiedade", cifrado);
            Assert.Equal(Texto, provedor.Descriptografar(cifrado));
        }

        [Fact]
        public void Mesmo_texto_gera_cifras_diferentes()
        {
            var provedor = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));

            Assert.NotEqual(provedor.Criptografar(Texto), provedor.Criptografar(Texto));
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public void Vazio_e_nulo_passam_direto(string? valor)
        {
            var provedor = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));

            Assert.Equal(valor, provedor.Criptografar(valor!));
            Assert.Equal(valor, provedor.Descriptografar(valor!));
        }

        [Fact]
        public void Cifra_adulterada_e_rejeitada()
        {
            var provedor = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));
            var cifrado = provedor.Criptografar(Texto);
            var pacote = Convert.FromBase64String(cifrado["v2:k1:".Length..]);
            pacote[^1] ^= 0x01;

            Assert.ThrowsAny<CryptographicException>(() => provedor.Descriptografar("v2:k1:" + Convert.ToBase64String(pacote)));
        }

        [Fact]
        public void Le_formato_legado_aes_cbc()
        {
            var provedor = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));

            Assert.Equal(Texto, provedor.Descriptografar(CifrarLegado(Texto, PostgresFixture.ChaveLegada)));
        }

        [Theory]
        [InlineData("123.456.789-00")]
        [InlineData("Rua das Flores, 100")]
        [InlineData("QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo=")] // base64 válido que não é AES-CBC
        public void Texto_puro_de_antes_da_criptografia_volta_como_esta(string valor)
        {
            var comChaveLegada = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));
            var semChaveLegada = PostgresFixture.CriarCriptografia("k1", chaveLegada: null, ("k1", ChaveK1));

            Assert.Equal(valor, comChaveLegada.Descriptografar(valor));
            Assert.Equal(valor, semChaveLegada.Descriptografar(valor));
        }

        [Fact]
        public void Rotacao_le_dados_da_chave_anterior_e_grava_com_a_nova()
        {
            var antigo = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));
            var rotacionado = PostgresFixture.CriarCriptografia("k2", ("k1", ChaveK1), ("k2", ChaveK2));
            var gravadoComK1 = antigo.Criptografar(Texto);

            Assert.Equal(Texto, rotacionado.Descriptografar(gravadoComK1));
            var gravadoComK2 = rotacionado.Criptografar(Texto);
            Assert.StartsWith("v2:k2:", gravadoComK2);
            Assert.Equal(Texto, rotacionado.Descriptografar(gravadoComK2));
        }

        [Fact]
        public void Dado_de_chave_removida_falha_em_vez_de_devolver_lixo()
        {
            var antigo = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));
            var soK2 = PostgresFixture.CriarCriptografia("k2", ("k2", ChaveK2));

            var ex = Assert.Throws<CryptographicException>(() => soK2.Descriptografar(antigo.Criptografar(Texto)));
            Assert.Contains("k1", ex.Message);
        }

        [Fact]
        public void Mesmo_id_com_chave_diferente_falha_na_autenticacao()
        {
            var original = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK1));
            var trocada = PostgresFixture.CriarCriptografia("k1", ("k1", ChaveK2));

            Assert.ThrowsAny<CryptographicException>(() => trocada.Descriptografar(original.Criptografar(Texto)));
        }

        [Theory]
        [InlineData("k9", 32, "Criptografia:ChaveAtual")]
        [InlineData("k1", 16, "32 bytes")]
        public void Configuracao_invalida_impede_a_criacao(string chaveAtual, int bytesDaChave, string mensagem)
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                PostgresFixture.CriarCriptografia(chaveAtual, ("k1", Convert.ToBase64String(new byte[bytesDaChave]))));

            Assert.Contains(mensagem, ex.Message);
        }

        // Mesmo esquema do formato anterior: chave = texto ajustado a 32 bytes, IV aleatório prefixado
        internal static string CifrarLegado(string texto, string chaveLegada)
        {
            using var aes = Aes.Create();
            aes.Key = Encoding.UTF8.GetBytes(chaveLegada.PadRight(32).Substring(0, 32));
            aes.GenerateIV();
            var cifrado = aes.EncryptCbc(Encoding.UTF8.GetBytes(texto), aes.IV);
            return Convert.ToBase64String(aes.IV.Concat(cifrado).ToArray());
        }
    }

    [Collection(PostgresCollection.Nome)]
    public class CriptografiaNoBancoTests
    {
        private readonly PostgresFixture _banco;

        public CriptografiaNoBancoTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        [Fact]
        public async Task Campo_sensivel_e_gravado_cifrado_e_lido_em_claro()
        {
            var evolucao = await InserirEvolucaoAsync("Notas sigilosas da sessão");

            Assert.StartsWith("v2:k1:", await LerNotasCruasAsync(evolucao.Id));
            Assert.Equal("Notas sigilosas da sessão", await LerNotasPeloEfAsync(evolucao.Id));
        }

        [Fact]
        public async Task Migrador_regrava_legado_cbc_e_texto_puro_em_v2()
        {
            var cbc = await InserirEvolucaoAsync("x");
            var puro = await InserirEvolucaoAsync("x");
            await GravarNotasCruasAsync(cbc.Id, ProvedorCriptografiaTests.CifrarLegado("Notas do formato antigo", PostgresFixture.ChaveLegada));
            await GravarNotasCruasAsync(puro.Id, "Notas de antes da criptografia");

            // Antes da migração o EF já lê os dois formatos
            Assert.Equal("Notas do formato antigo", await LerNotasPeloEfAsync(cbc.Id));
            Assert.Equal("Notas de antes da criptografia", await LerNotasPeloEfAsync(puro.Id));

            await using (var context = _banco.CriarContexto())
                await new MigradorCriptografia(context, _banco.Criptografia, NullLogger<MigradorCriptografia>.Instance).ExecutarAsync();

            Assert.StartsWith("v2:k1:", await LerNotasCruasAsync(cbc.Id));
            Assert.StartsWith("v2:k1:", await LerNotasCruasAsync(puro.Id));
            Assert.Equal("Notas do formato antigo", await LerNotasPeloEfAsync(cbc.Id));
            Assert.Equal("Notas de antes da criptografia", await LerNotasPeloEfAsync(puro.Id));
        }

        [Fact]
        public async Task Migrador_nao_mexe_em_legado_sem_a_chave_antiga()
        {
            var evolucao = await InserirEvolucaoAsync("x");
            var legado = ProvedorCriptografiaTests.CifrarLegado("Notas do formato antigo", PostgresFixture.ChaveLegada);
            await GravarNotasCruasAsync(evolucao.Id, legado);
            var semChaveLegada = PostgresFixture.CriarCriptografia("k1", chaveLegada: null, ("k1", PostgresFixture.NovaChave()));

            await using (var context = _banco.CriarContexto(semChaveLegada))
                await new MigradorCriptografia(context, semChaveLegada, NullLogger<MigradorCriptografia>.Instance).ExecutarAsync();

            // Regravar sem a chave antiga cifraria o base64 do CBC e perderia o dado de vez
            Assert.Equal(legado, await LerNotasCruasAsync(evolucao.Id));
        }

        [Fact]
        public async Task Rotacao_de_chave_mantem_dados_antigos_legiveis()
        {
            var k1 = PostgresFixture.NovaChave();
            var antes = PostgresFixture.CriarCriptografia("k1", ("k1", k1));
            var depois = PostgresFixture.CriarCriptografia("k2", ("k1", k1), ("k2", PostgresFixture.NovaChave()));

            var antiga = await InserirEvolucaoAsync("Gravada com k1", antes);
            var nova = await InserirEvolucaoAsync("Gravada com k2", depois);

            Assert.StartsWith("v2:k1:", await LerNotasCruasAsync(antiga.Id));
            Assert.StartsWith("v2:k2:", await LerNotasCruasAsync(nova.Id));
            Assert.Equal("Gravada com k1", await LerNotasPeloEfAsync(antiga.Id, depois));
            Assert.Equal("Gravada com k2", await LerNotasPeloEfAsync(nova.Id, depois));
        }

        private async Task<EvolucaoClinica> InserirEvolucaoAsync(string notas, ProvedorCriptografia? criptografia = null)
        {
            var evolucao = new EvolucaoClinica(Guid.NewGuid(), Guid.NewGuid(), notas);
            await using var context = _banco.CriarContexto(criptografia);
            context.EvolucoesClinicas.Add(evolucao);
            await context.SaveChangesAsync();
            return evolucao;
        }

        private async Task<string> LerNotasPeloEfAsync(Guid id, ProvedorCriptografia? criptografia = null)
        {
            await using var context = _banco.CriarContexto(criptografia);
            return await context.EvolucoesClinicas.AsNoTracking().Where(e => e.Id == id).Select(e => e.Notas).SingleAsync();
        }

        private async Task<string> LerNotasCruasAsync(Guid id)
        {
            await using var context = _banco.CriarContexto();
            return await context.Database
                .SqlQuery<string>($"""SELECT "Notas" AS "Value" FROM "EvolucoesClinicas" WHERE "Id" = {id}""")
                .SingleAsync();
        }

        private async Task GravarNotasCruasAsync(Guid id, string notas)
        {
            await using var context = _banco.CriarContexto();
            await context.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "EvolucoesClinicas" SET "Notas" = {notas} WHERE "Id" = {id}""");
        }
    }
}
