using System;
using System.Linq;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Domain.Entities
{
    public class Paciente
    {
        public Guid Id { get; private set; } // O ID será gerado a partir do Sub do Google, ou mantido como GUID próprio.
        public string Nome { get; private set; }
        public string Email { get; private set; }
        
        // Novos campos do Perfil
        public string CPF { get; private set; }
        public string TelefoneWhatsApp { get; private set; }
        public DateTime DataNascimento { get; private set; }
        public string CEP { get; private set; }
        public string EnderecoCompleto { get; private set; }
        public string NomeContatoEmergencia { get; private set; }
        public string NumeroContatoEmergencia { get; private set; }

        public DateTime DataCadastro { get; private set; }
        
        // Consentimento LGPD
        public DateTime? DataAceiteTermos { get; private set; }

        // Condições de atendimento definidas pelo psicólogo
        public TipoAtendimento TipoAtendimento { get; private set; } = TipoAtendimento.Padrao;
        public decimal ValorSessao { get; private set; }
        public int DuracaoMinutos { get; private set; }
        public bool Ativo { get; private set; } = true;
        public DateTime? CondicoesAtualizadasEm { get; private set; }
        public string? CondicoesAtualizadasPor { get; private set; }
        public DateTime? ExcluidoEm { get; private set; }
        public string? ExcluidoPor { get; private set; }
        public bool EstaExcluido => ExcluidoEm.HasValue;

        public const decimal ValorSessaoMinimo = 1m;
        public const decimal ValorSessaoMaximo = 2000m;

        protected Paciente() { } // EF Core

        public Paciente(Guid id, string nome, string email, string cpf, string telefoneWhatsApp, DateTime dataNascimento, string cep, string enderecoCompleto, string nomeContatoEmergencia, string numeroContatoEmergencia, bool aceiteTermos, decimal valorSessao, int duracaoMinutos)
        {
            if (id == Guid.Empty)
                throw new DomainValidationException("Identificador do paciente inválido.");

            ValidarCondicoes(valorSessao, duracaoMinutos);
            ValidarDadosCadastrais(nome, email, cpf, telefoneWhatsApp, dataNascimento, cep, enderecoCompleto, nomeContatoEmergencia, numeroContatoEmergencia);

            ValorSessao = valorSessao;
            DuracaoMinutos = duracaoMinutos;

            Id = id;
            Nome = nome.Trim();
            Email = email.Trim();
            CPF = cpf.Trim();
            TelefoneWhatsApp = telefoneWhatsApp.Trim();
            DataNascimento = dataNascimento;
            CEP = cep?.Trim() ?? string.Empty;
            EnderecoCompleto = enderecoCompleto.Trim();
            NomeContatoEmergencia = nomeContatoEmergencia?.Trim() ?? string.Empty;
            NumeroContatoEmergencia = numeroContatoEmergencia?.Trim() ?? string.Empty;
            DataCadastro = DateTime.UtcNow;
            
            if (aceiteTermos)
            {
                DataAceiteTermos = DateTime.UtcNow;
            }
        }

        public void AtualizarPerfil(string nome, string cpf, string telefoneWhatsApp, DateTime dataNascimento, string cep, string enderecoCompleto, string nomeContatoEmergencia, string numeroContatoEmergencia)
        {
            GarantirNaoExcluido();
            ValidarDadosCadastrais(nome, Email, cpf, telefoneWhatsApp, dataNascimento, cep, enderecoCompleto, nomeContatoEmergencia, numeroContatoEmergencia);

            Nome = nome.Trim();
            CPF = cpf.Trim();
            TelefoneWhatsApp = telefoneWhatsApp.Trim();
            DataNascimento = dataNascimento;
            CEP = cep?.Trim() ?? string.Empty;
            EnderecoCompleto = enderecoCompleto.Trim();
            NomeContatoEmergencia = nomeContatoEmergencia?.Trim() ?? string.Empty;
            NumeroContatoEmergencia = numeroContatoEmergencia?.Trim() ?? string.Empty;
        }

        public void DefinirCondicoesAtendimento(TipoAtendimento tipo, decimal valorSessao, int duracaoMinutos, string atualizadoPor)
        {
            GarantirNaoExcluido();
            if (!Enum.IsDefined(tipo))
                throw new DomainValidationException("Tipo de atendimento inválido.");
            ValidarCondicoes(valorSessao, duracaoMinutos);

            TipoAtendimento = tipo;
            ValorSessao = valorSessao;
            DuracaoMinutos = duracaoMinutos;
            RegistrarAlteracao(atualizadoPor);
        }

        public void Desativar(string atualizadoPor)
        {
            GarantirNaoExcluido();
            Ativo = false;
            RegistrarAlteracao(atualizadoPor);
        }

        public void Reativar(string atualizadoPor)
        {
            GarantirNaoExcluido();
            Ativo = true;
            RegistrarAlteracao(atualizadoPor);
        }

        public void Excluir(string excluidoPor, DateTime agoraUtc)
        {
            if (string.IsNullOrWhiteSpace(excluidoPor))
                throw new DomainValidationException("Identificação de quem exclui é obrigatória.");
            if (EstaExcluido)
                throw new DomainValidationException("Este paciente já está excluído.");

            ExcluidoEm = agoraUtc;
            ExcluidoPor = excluidoPor.Trim();
            Ativo = false;
        }

        public void Restaurar(string restauradoPor)
        {
            if (string.IsNullOrWhiteSpace(restauradoPor))
                throw new DomainValidationException("Identificação de quem restaura é obrigatória.");
            if (!EstaExcluido)
                throw new DomainValidationException("Este paciente não está excluído.");

            ExcluidoEm = null;
            ExcluidoPor = null;
            Ativo = true;
            RegistrarAlteracao(restauradoPor.Trim());
        }

        private void GarantirNaoExcluido()
        {
            if (EstaExcluido)
                throw new DomainValidationException("Não é possível alterar um paciente excluído. Restaure o cadastro antes de editar.");
        }

        private void RegistrarAlteracao(string atualizadoPor)
        {
            CondicoesAtualizadasEm = DateTime.UtcNow;
            CondicoesAtualizadasPor = atualizadoPor;
        }

        private static void ValidarDadosCadastrais(
            string? nome,
            string? email,
            string? cpf,
            string? telefoneWhatsApp,
            DateTime dataNascimento,
            string? cep,
            string? enderecoCompleto,
            string? nomeContatoEmergencia,
            string? numeroContatoEmergencia)
        {
            nome = nome?.Trim() ?? string.Empty;
            email = email?.Trim() ?? string.Empty;
            cpf = cpf?.Trim() ?? string.Empty;
            telefoneWhatsApp = telefoneWhatsApp?.Trim() ?? string.Empty;
            cep = cep?.Trim() ?? string.Empty;
            enderecoCompleto = enderecoCompleto?.Trim() ?? string.Empty;
            nomeContatoEmergencia = nomeContatoEmergencia?.Trim() ?? string.Empty;
            numeroContatoEmergencia = numeroContatoEmergencia?.Trim() ?? string.Empty;

            if (nome.Length is < 2 or > 150)
                throw new DomainValidationException("O nome deve ter entre 2 e 150 caracteres.");
            if (email.Length > 150)
                throw new DomainValidationException("O e-mail excede o tamanho máximo permitido.");
            if (cpf.Length > 14 || !CpfValido(cpf))
                throw new DomainValidationException("CPF inválido.");
            if (telefoneWhatsApp.Length > 20 || !TelefoneValido(telefoneWhatsApp))
                throw new DomainValidationException("Telefone WhatsApp inválido.");
            if (dataNascimento.Date < new DateTime(1900, 1, 1) || dataNascimento.Date > DateTime.UtcNow.Date)
                throw new DomainValidationException("Data de nascimento inválida.");
            if (!string.IsNullOrEmpty(cep))
            {
                var digitosCep = ApenasDigitos(cep);
                if (cep.Length > 10 || digitosCep.Length != 8)
                    throw new DomainValidationException("CEP inválido. Use 8 dígitos (ex.: 00000-000).");
            }
            if (enderecoCompleto.Length is < 5 or > 300)
                throw new DomainValidationException("O endereço deve ter entre 5 e 300 caracteres.");
            if (nomeContatoEmergencia.Length > 150)
                throw new DomainValidationException("O nome do contato de emergência deve ter no máximo 150 caracteres.");
            if (!string.IsNullOrEmpty(numeroContatoEmergencia) && (numeroContatoEmergencia.Length > 20 || !TelefoneValido(numeroContatoEmergencia)))
                throw new DomainValidationException("Telefone do contato de emergência inválido.");
        }

        private static string ApenasDigitos(string valor) => new(valor.Where(char.IsDigit).ToArray());

        private static bool TelefoneValido(string telefone)
        {
            var digitos = ApenasDigitos(telefone);
            return digitos.Length is >= 10 and <= 13;
        }

        private static bool CpfValido(string cpf)
        {
            var digitos = ApenasDigitos(cpf);
            if (digitos.Length != 11 || digitos.Distinct().Count() == 1)
                return false;

            int soma1 = 0, soma2 = 0;
            for (var i = 0; i < 9; i++)
            {
                var d = digitos[i] - '0';
                soma1 += d * (10 - i);
                soma2 += d * (11 - i);
            }

            var dv1 = soma1 % 11 < 2 ? 0 : 11 - (soma1 % 11);
            soma2 += dv1 * 2;
            var dv2 = soma2 % 11 < 2 ? 0 : 11 - (soma2 % 11);

            return (digitos[9] - '0') == dv1 && (digitos[10] - '0') == dv2;
        }

        private static void ValidarCondicoes(decimal valorSessao, int duracaoMinutos)
        {
            if (valorSessao < ValorSessaoMinimo || valorSessao > ValorSessaoMaximo)
                throw new DomainValidationException($"O valor da sessão deve estar entre R$ {ValorSessaoMinimo:N2} e R$ {ValorSessaoMaximo:N2}.");
            if (decimal.Round(valorSessao, 2) != valorSessao)
                throw new DomainValidationException("O valor da sessão deve ter no máximo 2 casas decimais.");
            if (duracaoMinutos <= 0)
                throw new DomainValidationException("A duração da sessão deve ser maior que zero.");
        }
    }
}
