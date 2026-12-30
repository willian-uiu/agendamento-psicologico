using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;

namespace AgendamentoPsicologico.Pagamentos.Application.Interfaces
{
    // Porta para o provedor de pagamentos (implementada pelo Mercado Pago na Infrastructure)
    public interface IGatewayPagamento
    {
        Task<GerarPixResponse> GerarPixAsync(GerarPixRequest request);
        Task<PagarCartaoResponse> PagarComCartaoAsync(PagarCartaoRequest request);
        Task<StatusPagamento> ConsultarStatusAsync(string pagamentoId);
    }
}
