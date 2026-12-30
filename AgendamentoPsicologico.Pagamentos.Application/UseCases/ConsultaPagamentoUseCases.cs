using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Application.Interfaces;

namespace AgendamentoPsicologico.Pagamentos.Application.UseCases
{
    // A interface define o contrato simples: dado um ID, o pagamento foi sucesso?
    public interface IConsultarPagamentoUseCase
    {
        Task<StatusPagamento> ConsultarStatusAsync(string pagamentoId);
    }

    public class ConsultarPagamentoUseCase : IConsultarPagamentoUseCase
    {
        private readonly IGatewayPagamento _gateway;

        public ConsultarPagamentoUseCase(IGatewayPagamento gateway)
        {
            _gateway = gateway;
        }

        public async Task<StatusPagamento> ConsultarStatusAsync(string pagamentoId)
        {
            if (string.IsNullOrEmpty(pagamentoId))
                return new StatusPagamento(false, string.Empty);

            // A fonte da verdade é a API do provedor, nunca o corpo do webhook
            return await _gateway.ConsultarStatusAsync(pagamentoId);
        }
    }
}
