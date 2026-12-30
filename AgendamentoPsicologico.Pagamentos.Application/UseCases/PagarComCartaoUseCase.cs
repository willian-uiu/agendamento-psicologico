using System;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Application.Interfaces;

namespace AgendamentoPsicologico.Pagamentos.Application.UseCases
{
    public interface IPagarComCartaoUseCase
    {
        Task<PagarCartaoResponse> ExecutarAsync(PagarCartaoRequest request);
    }

    public class PagarComCartaoUseCase : IPagarComCartaoUseCase
    {
        private readonly IGatewayPagamento _gateway;

        public PagarComCartaoUseCase(IGatewayPagamento gateway)
        {
            _gateway = gateway;
        }

        public Task<PagarCartaoResponse> ExecutarAsync(PagarCartaoRequest request)
        {
            if (request.Valor <= 0)
                throw new ArgumentException("O valor da cobrança deve ser maior que zero.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.TokenCartao))
                throw new ArgumentException("Token do cartão é obrigatório.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.PaymentMethodId))
                throw new ArgumentException("Bandeira/método do cartão é obrigatório.", nameof(request));
            if (request.Parcelas < 1 || request.Parcelas > 12)
                throw new ArgumentException("O número de parcelas deve estar entre 1 e 12.", nameof(request));

            var cpfDigitos = new string((request.CpfPagador ?? string.Empty).Where(char.IsDigit).ToArray());
            if (cpfDigitos.Length != 11)
                throw new ArgumentException("CPF do pagador inválido.", nameof(request));

            var requestNormalizado = request with
            {
                TokenCartao = request.TokenCartao.Trim(),
                PaymentMethodId = request.PaymentMethodId.Trim(),
                IssuerId = string.IsNullOrWhiteSpace(request.IssuerId) ? null : request.IssuerId.Trim(),
                CpfPagador = cpfDigitos
            };

            return _gateway.PagarComCartaoAsync(requestNormalizado);
        }
    }
}
