using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices
{
    public class MockEmailService : IEmailService
    {
        private readonly ILogger<MockEmailService> _logger;

        public MockEmailService(ILogger<MockEmailService> logger)
        {
            _logger = logger;
        }

        public Task EnviarEmailConfirmacaoAsync(Consulta consulta)
        {
            _logger.LogInformation("===============================================");
            _logger.LogInformation("MOCK EMAIL: Enviando e-mail de mentira");
            _logger.LogInformation($"Para o Paciente ID: {consulta.PacienteId}");
            _logger.LogInformation($"Status da Consulta: {consulta.Status}");
            _logger.LogInformation($"Data da Consulta: {consulta.DataHora}");
            _logger.LogInformation("===============================================");
            
            return Task.CompletedTask;
        }

        public Task EnviarEmailReagendamentoAsync(Consulta consulta)
        {
            _logger.LogInformation("MOCK EMAIL: reagendamento da consulta {ConsultaId} para {DataHora}", consulta.Id, consulta.DataHora);
            return Task.CompletedTask;
        }

        public Task EnviarEmailPagamentoSemHorarioAsync(Consulta consulta)
        {
            _logger.LogInformation("MOCK EMAIL: pagamento sem horário para a consulta {ConsultaId}", consulta.Id);
            return Task.CompletedTask;
        }

        public Task EnviarEmailCancelamentoAsync(Consulta consulta, bool estavaPaga)
        {
            _logger.LogInformation("MOCK EMAIL: cancelamento da consulta {ConsultaId} (paga={EstavaPaga})", consulta.Id, estavaPaga);
            return Task.CompletedTask;
        }

        public Task EnviarAvisoPsicologoAsync(string destinatario, string assunto, string corpo)
        {
            _logger.LogInformation("MOCK EMAIL: aviso ao psicólogo: {Assunto}", assunto);
            return Task.CompletedTask;
        }
    }
}
