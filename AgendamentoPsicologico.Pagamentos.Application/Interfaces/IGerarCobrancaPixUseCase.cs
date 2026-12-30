using System.Threading.Tasks;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;

namespace AgendamentoPsicologico.Pagamentos.Application.Interfaces
{
    public interface IGerarCobrancaPixUseCase
    {
        Task<GerarPixResponse> ExecutarAsync(GerarPixRequest request);
    }
}
