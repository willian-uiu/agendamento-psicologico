using System;

namespace AgendamentoPsicologico.Pagamentos.Application.DTOs
{
    public record GerarPixRequest(
        Guid ConsultaId,
        decimal Valor,
        string EmailPaciente,
        string NomePaciente,
        DateTime DataExpiracao
    );

    public record GerarPixResponse(
        string QrCodeCopiaECola,
        string QrCodeBase64,
        string TransacaoId
    );

    public record PagarCartaoRequest(
        Guid ReferenciaId,
        Guid TentativaId,
        decimal Valor,
        string TokenCartao,
        string PaymentMethodId,
        int Parcelas,
        string? IssuerId,
        string EmailPagador,
        string NomePagador,
        string CpfPagador
    );

    public enum ResultadoPagamentoCartao
    {
        Aprovado = 1,
        EmAnalise = 2,
        Recusado = 3
    }

    public record PagarCartaoResponse(
        ResultadoPagamentoCartao Resultado,
        string TransacaoId,
        string Status,
        string? StatusDetail,
        string Mensagem,
        decimal? ValorPago = null,
        string? Moeda = null,
        int Parcelas = 1
    );

    // ConsultaId vem do external_reference definido ao gerar a ordem; ValorPago, Moeda e FormaPagamento garantem integridade
    public record StatusPagamento(
        bool Aprovado,
        string ConsultaId,
        decimal? ValorPago = null,
        string? Moeda = null,
        string? FormaPagamento = null,
        int? Parcelas = null
    );
}
