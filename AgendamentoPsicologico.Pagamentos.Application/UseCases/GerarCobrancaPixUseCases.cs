using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Application.Interfaces;

namespace AgendamentoPsicologico.Pagamentos.Application.UseCases
{
    public class GerarCobrancaPixUseCase : IGerarCobrancaPixUseCase
    {
        private readonly IGatewayPagamento _gateway;

        public GerarCobrancaPixUseCase(IGatewayPagamento gateway)
        {
            _gateway = gateway;
        }

        public Task<GerarPixResponse> ExecutarAsync(GerarPixRequest request)
        {
            if (request.Valor <= 0)
                throw new ArgumentException("O valor da cobrança deve ser maior que zero.", nameof(request));

            return _gateway.GerarPixAsync(request);
        }
    }
}
