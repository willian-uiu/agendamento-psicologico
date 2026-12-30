using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.Exportacao
{
    // Gera o arquivo CSV de importação em lote no layout oficial do Carnê-Leão Web / Receita Saúde (RFB):
    // - Sem linha de cabeçalho
    // - 12 campos separados por ponto e vírgula (;)
    // - Codificação ISO-8859-1 (Latin-1)
    // - Máximo de 1.000 linhas por arquivo, todas no mesmo ano-calendário
    // - Código de rendimento R01.001.001 (trabalho não assalariado) e ocupação 255 (Psicólogo)
    public static class GeradorLoteReceitaSaudeCsv
    {
        public const string ContentTypeCsv = "text/csv; charset=iso-8859-1";
        public const string CodigoRendimento = "R01.001.001";
        public const string CodigoOcupacaoPsicologo = "255";
        public const int LimiteLinhasPorArquivo = 1000;

        public static byte[] Gerar(FaturamentoResult faturamento)
        {
            if (faturamento.Detalhes.Count == 0)
                throw new DomainValidationException("Não há atendimentos pagos neste período para gerar o lote do Receita Saúde.");

            if (faturamento.Detalhes.Count > LimiteLinhasPorArquivo)
                throw new DomainValidationException($"O Receita Saúde aceita no máximo {LimiteLinhasPorArquivo} lançamentos por arquivo. Divida o período em intervalos menores.");

            var anosEncontrados = new HashSet<int>();
            var sb = new StringBuilder();

            foreach (var item in faturamento.Detalhes)
            {
                if (!DateOnly.TryParseExact(item.DataPagamento, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dataPag))
                    throw new DomainValidationException($"Data de pagamento inválida para o paciente '{item.NomeCompleto}'.");

                anosEncontrados.Add(dataPag.Year);

                var cpfDigitos = new string((item.Cpf ?? string.Empty).Where(char.IsDigit).ToArray());
                if (cpfDigitos.Length != 11)
                    throw new DomainValidationException($"Não foi possível gerar o lote: o paciente '{item.NomeCompleto}' está sem CPF válido cadastrado.");

                // Formato numérico da RFB: vírgula decimal, sem separador de milhar (ex.: 1500,50)
                var valorFormatado = item.Valor.ToString("0.00", Formatacao.PtBr);
                var historico = SanitizarTexto($"Atendimento psicologico - sessao {item.Data}");

                // 12 colunas:
                // 1:Data | 2:CodRendimento | 3:CodOcupacao | 4:Valor | 5:Deducao(vazio) | 6:Historico
                // 7:PF | 8:CpfPagador | 9:CpfBeneficiario | 10:CpfNaoInformado(vazio) | 11:CNPJ(vazio) | 12:IRRF(vazio)
                sb.Append(item.DataPagamento).Append(';')
                  .Append(CodigoRendimento).Append(';')
                  .Append(CodigoOcupacaoPsicologo).Append(';')
                  .Append(valorFormatado).Append(';')
                  .Append(';') // 5: dedução vazia
                  .Append(historico).Append(';')
                  .Append("PF").Append(';')
                  .Append(cpfDigitos).Append(';')
                  .Append(cpfDigitos).Append(';')
                  .Append(';') // 10: indicador CPF não informado vazio
                  .Append(';') // 11: CNPJ vazio
                  .Append("\r\n"); // 12: indicador IRRF vazio
            }

            if (anosEncontrados.Count > 1)
                throw new DomainValidationException("O lote do Receita Saúde exige lançamentos dentro do mesmo ano-calendário. Filtre um período dentro de um único ano.");

            return Encoding.Latin1.GetBytes(sb.ToString());
        }

        public static string NomeArquivo(FaturamentoResult faturamento) =>
            faturamento.DataInicio == faturamento.DataFim
                ? $"lote-receita-saude-{faturamento.DataInicio}.csv"
                : $"lote-receita-saude-{faturamento.DataInicio}-a-{faturamento.DataFim}.csv";

        private static string SanitizarTexto(string texto)
        {
            var limpo = texto.Replace(";", " ").Replace("\r", " ").Replace("\n", " ").Trim();
            return limpo.Length <= 255 ? limpo : limpo[..255];
        }
    }
}
