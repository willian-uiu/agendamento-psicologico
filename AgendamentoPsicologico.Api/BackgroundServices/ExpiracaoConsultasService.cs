using AgendamentoPsicologico.Agendamentos.Application.Interfaces;

namespace AgendamentoPsicologico.Api.BackgroundServices
{
    // Cancela consultas pendentes cujo prazo de pagamento venceu, liberando o horário na agenda
    public class ExpiracaoConsultasService : BackgroundService
    {
        private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ExpiracaoConsultasService> _logger;

        public ExpiracaoConsultasService(IServiceScopeFactory scopeFactory, ILogger<ExpiracaoConsultasService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Intervalo);

            do
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var repository = scope.ServiceProvider.GetRequiredService<IConsultaRepository>();
                    var expiradas = await repository.ExpirarPendentesVencidasAsync(DateTime.UtcNow);

                    if (expiradas > 0)
                        _logger.LogInformation("{Quantidade} consulta(s) pendente(s) expirada(s).", expiradas);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Falha ao expirar consultas pendentes.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
