using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Tests.Domain
{
    public class PacienteValidacaoTests
    {
        private const string CpfValido = "529.982.247-25";

        [Fact]
        public void Aceita_dados_cadastrais_validos()
        {
            var paciente = new Paciente(
                Guid.NewGuid(),
                "Maria da Silva",
                "maria@teste.local",
                CpfValido,
                "(11) 98765-4321",
                new DateTime(1990, 5, 10),
                "01001-000",
                "Praça da Sé, 100, Sé, São Paulo - SP",
                "João da Silva",
                "(11) 91234-5678",
                true,
                150m,
                50);

            Assert.Equal("Maria da Silva", paciente.Nome);
            Assert.Equal(CpfValido, paciente.CPF);
        }

        [Theory]
        [InlineData("000.000.000-00")]
        [InlineData("123.456.789-00")]
        [InlineData("123")]
        public void Rejeita_cpf_invalido(string cpfInvalido)
        {
            Assert.Throws<DomainValidationException>(() => new Paciente(
                Guid.NewGuid(), "Maria", "maria@teste.local", cpfInvalido, "(11) 98765-4321",
                new DateTime(1990, 5, 10), "01001-000", "Rua das Flores, 100", "João", "(11) 91234-5678", true, 150m, 50));
        }

        [Fact]
        public void Rejeita_endereco_acima_do_limite_de_tamanho()
        {
            var enderecoGigante = new string('A', 301);

            Assert.Throws<DomainValidationException>(() => new Paciente(
                Guid.NewGuid(), "Maria", "maria@teste.local", CpfValido, "(11) 98765-4321",
                new DateTime(1990, 5, 10), "01001-000", enderecoGigante, "João", "(11) 91234-5678", true, 150m, 50));
        }

        [Fact]
        public void Rejeita_cep_invalido()
        {
            Assert.Throws<DomainValidationException>(() => new Paciente(
                Guid.NewGuid(), "Maria", "maria@teste.local", CpfValido, "(11) 98765-4321",
                new DateTime(1990, 5, 10), "1234567890123", "Rua das Flores, 100", "João", "(11) 91234-5678", true, 150m, 50));
        }

        [Fact]
        public void Rejeita_data_nascimento_no_futuro()
        {
            Assert.Throws<DomainValidationException>(() => new Paciente(
                Guid.NewGuid(), "Maria", "maria@teste.local", CpfValido, "(11) 98765-4321",
                DateTime.UtcNow.AddDays(1), "01001-000", "Rua das Flores, 100", "João", "(11) 91234-5678", true, 150m, 50));
        }
    }
}
