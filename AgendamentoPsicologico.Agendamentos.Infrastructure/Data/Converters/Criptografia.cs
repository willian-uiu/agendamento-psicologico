using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Configuration;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters
{
    // Criptografia de campos sensíveis (LGPD) com AES-256-GCM, que também detecta adulteração.
    // Formato gravado: "v2:{idDaChave}:{base64(nonce | tag | texto cifrado)}".
    // O id da chave permite trocar a chave no futuro: dados antigos continuam legíveis com a chave anterior.
    //
    // Configuração:
    //   "Criptografia": { "ChaveAtual": "k1", "Chaves": { "k1": "<32 bytes em base64>" } }
    //   "EncryptionKey": "<chave antiga>"  (opcional; só para ler dados do formato anterior, AES-CBC)
    public class ProvedorCriptografia
    {
        public const string Prefixo = "v2:";
        private const int TamanhoNonce = 12;
        private const int TamanhoTag = 16;

        private readonly string _idChaveAtual;
        private readonly Dictionary<string, byte[]> _chaves;
        private readonly string? _chaveLegada;

        public ProvedorCriptografia(IConfiguration configuration)
        {
            var secao = configuration.GetSection("Criptografia");
            _idChaveAtual = secao["ChaveAtual"]
                ?? throw new InvalidOperationException("Configure 'Criptografia:ChaveAtual' e 'Criptografia:Chaves'. A API não sobe sem chave de criptografia.");

            _chaves = secao.GetSection("Chaves").GetChildren().ToDictionary(c => c.Key, c => LerChave(c.Key, c.Value));
            if (!_chaves.ContainsKey(_idChaveAtual))
                throw new InvalidOperationException($"'Criptografia:ChaveAtual' = '{_idChaveAtual}' não existe em 'Criptografia:Chaves'.");
            if (_chaves.Keys.Any(id => id.Contains(':')))
                throw new InvalidOperationException("Ids de chave não podem conter ':'.");

            _chaveLegada = configuration["EncryptionKey"];
        }

        public bool TemChaveLegada => !string.IsNullOrEmpty(_chaveLegada);

        private static byte[] LerChave(string id, string? base64)
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(base64 ?? ""); }
            catch (FormatException) { throw new InvalidOperationException($"Chave de criptografia '{id}' não está em base64."); }
            if (bytes.Length != 32)
                throw new InvalidOperationException($"Chave de criptografia '{id}' deve ter 32 bytes (256 bits); tem {bytes.Length}.");
            return bytes;
        }

        public string Criptografar(string texto)
        {
            if (string.IsNullOrEmpty(texto))
                return texto;

            var claro = Encoding.UTF8.GetBytes(texto);
            var nonce = RandomNumberGenerator.GetBytes(TamanhoNonce);
            var tag = new byte[TamanhoTag];
            var cifrado = new byte[claro.Length];

            using (var aes = new AesGcm(_chaves[_idChaveAtual], TamanhoTag))
                aes.Encrypt(nonce, claro, cifrado, tag);

            var pacote = new byte[TamanhoNonce + TamanhoTag + cifrado.Length];
            Buffer.BlockCopy(nonce, 0, pacote, 0, TamanhoNonce);
            Buffer.BlockCopy(tag, 0, pacote, TamanhoNonce, TamanhoTag);
            Buffer.BlockCopy(cifrado, 0, pacote, TamanhoNonce + TamanhoTag, cifrado.Length);

            return $"{Prefixo}{_idChaveAtual}:{Convert.ToBase64String(pacote)}";
        }

        public string Descriptografar(string valor)
        {
            if (string.IsNullOrEmpty(valor))
                return valor;

            if (!valor.StartsWith(Prefixo, StringComparison.Ordinal))
                return LerFormatoLegado(valor);

            var partes = valor.Split(':', 3);
            if (partes.Length != 3 || !_chaves.TryGetValue(partes[1], out var chave))
                throw new CryptographicException($"Dado criptografado com chave desconhecida ('{(partes.Length > 1 ? partes[1] : "?")}').");

            var pacote = Convert.FromBase64String(partes[2]);
            if (pacote.Length < TamanhoNonce + TamanhoTag)
                throw new CryptographicException("Dado criptografado corrompido.");

            var nonce = pacote.AsSpan(0, TamanhoNonce);
            var tag = pacote.AsSpan(TamanhoNonce, TamanhoTag);
            var cifrado = pacote.AsSpan(TamanhoNonce + TamanhoTag);
            var claro = new byte[cifrado.Length];

            // Lança AuthenticationTagMismatchException se o dado foi alterado no banco
            using (var aes = new AesGcm(chave, TamanhoTag))
                aes.Decrypt(nonce, cifrado, tag, claro);

            return Encoding.UTF8.GetString(claro);
        }

        // Dados gravados antes desta versão: AES-CBC com a chave antiga, ou texto puro (campos que
        // ainda não eram criptografados). Só é usado até a migração automática regravar tudo em v2.
        private string LerFormatoLegado(string valor)
        {
            if (!TemChaveLegada)
                return valor;

            try
            {
                var completo = Convert.FromBase64String(valor);
                if (completo.Length <= 16)
                    return valor;

                using var aes = Aes.Create();
                aes.Key = Encoding.UTF8.GetBytes(_chaveLegada!.PadRight(32).Substring(0, 32));
                aes.IV = completo.AsSpan(0, 16).ToArray();

                using var ms = new MemoryStream(completo, 16, completo.Length - 16);
                using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);
                using var leitor = new StreamReader(cs);
                return leitor.ReadToEnd();
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException)
            {
                return valor; // texto puro de antes da criptografia
            }
        }
    }

    public class CampoCriptografadoConverter : ValueConverter<string, string>
    {
        public CampoCriptografadoConverter(ProvedorCriptografia provedor)
            : base(v => provedor.Criptografar(v), v => provedor.Descriptografar(v))
        {
        }
    }
}
