using AgendamentoPsicologico.Agendamentos.Application.UseCases;

namespace AgendamentoPsicologico.Api.BackgroundServices
{
    // Executa a fila de tarefas (Google Agenda e e-mails) com novas tentativas; ver ProcessarTarefasUseCase
    public class ProcessadorTarefasService : BackgroundService
    {
        private static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(15);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ProcessadorTarefasService> _logger;

        public ProcessadorTarefasService(IServiceScopeFactory scopeFactory, ILogger<ProcessadorTarefasService> logger)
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
                    var processadas = await scope.ServiceProvider.GetRequiredService<ProcessarTarefasUseCase>().ExecutarAsync();

                    if (processadas > 0)
                        _logger.LogInformation("{Quantidade} tarefa(s) da fila processada(s).", processadas);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Falha ao processar a fila de tarefas.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
