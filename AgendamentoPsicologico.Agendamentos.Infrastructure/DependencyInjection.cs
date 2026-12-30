using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters;
using AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddAgendamentosModule(this IServiceCollection services, IConfiguration configuration)
        {
            // Configuração da agenda: ID do psicólogo, fuso e valores iniciais do cadastro (o resto vem do banco)
            var agendaOptions = configuration.GetSection("Agenda").Get<AgendaOptions>() ?? new AgendaOptions();
            agendaOptions.Validar(); // Falha na inicialização se a configuração estiver incompleta ou inválida
            services.AddSingleton(agendaOptions);

            // Criptografia de dados sensíveis: a API não sobe sem chave válida (validação no construtor)
            services.AddSingleton(new ProvedorCriptografia(configuration));
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection")));
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<MigradorCriptografia>();

            // Repositórios
            services.AddScoped<IConsultaRepository, ConsultaRepository>();
            services.AddScoped<IEvolucaoClinicaRepository, EvolucaoClinicaRepository>();
            services.AddScoped<IPacienteRepository, PacienteRepository>();
            services.AddScoped<IPsicologoRepository, PsicologoRepository>();
            services.AddScoped<ITarefaRepository, TarefaRepository>();
            services.AddScoped<IPendenciaRepository, PendenciaRepository>();

            // Serviços externos
            services.AddScoped<GoogleCalendarService>();
            services.AddScoped<ICalendarService>(sp => sp.GetRequiredService<GoogleCalendarService>());
            services.AddScoped<IAgendaPsicologoService>(sp => sp.GetRequiredService<GoogleCalendarService>());
            services.AddScoped<IEmailService, SmtpEmailService>();

            // Casos de uso
            services.AddScoped<PsicologoAtual>();
            services.AddScoped<InicializarPsicologoUseCase>();
            services.AddScoped<AtualizarConfiguracoesPsicologoUseCase>();
            services.AddScoped<AgendarConsultaUseCase>();
            services.AddScoped<AgendarPacoteUseCase>();
            services.AddScoped<CancelarConsultaUseCase>();
            services.AddScoped<ReagendarConsultaUseCase>();
            services.AddScoped<ConfirmarPagamentoUseCase>();
            services.AddScoped<AlterarStatusPagamentoManualUseCase>();
            services.AddScoped<ObterHorariosDisponiveisUseCase>();
            services.AddScoped<ObterMetricasSemanaisUseCase>();
            services.AddScoped<ObterFaturamentoUseCase>();
            services.AddScoped<ObterPacientesRecentesUseCase>();
            services.AddScoped<RegistrarEvolucaoUseCase>();
            services.AddScoped<ObterEvolucoesPacienteUseCase>();
            services.AddScoped<ListarPacientesUseCase>();
            services.AddScoped<ObterPacienteDetalheUseCase>();
            services.AddScoped<AtualizarCondicoesPacienteUseCase>();
            services.AddScoped<ExcluirPacienteUseCase>();
            services.AddScoped<RestaurarPacienteUseCase>();
            services.AddScoped<ProcessarTarefasUseCase>();
            services.AddScoped<PendenciasUseCase>();

            return services;
        }
    }
}
