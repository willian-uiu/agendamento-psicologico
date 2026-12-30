using AgendamentoPsicologico.Pagamentos.Application.Interfaces;
using AgendamentoPsicologico.Pagamentos.Application.UseCases;
using AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AgendamentoPsicologico.Pagamentos.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddPagamentosModule(this IServiceCollection services)
        {
            services.AddHttpClient<IGatewayPagamento, MercadoPagoGateway>();
            services.AddScoped<IGerarCobrancaPixUseCase, GerarCobrancaPixUseCase>();
            services.AddScoped<IPagarComCartaoUseCase, PagarComCartaoUseCase>();
            services.AddScoped<IConsultarPagamentoUseCase, ConsultarPagamentoUseCase>();
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<ValidadorAssinaturaMercadoPago>();
            return services;
        }
    }
}
