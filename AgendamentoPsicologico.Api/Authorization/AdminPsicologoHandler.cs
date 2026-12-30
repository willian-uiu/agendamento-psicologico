using System.Security.Claims;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application;
using Microsoft.AspNetCore.Authorization;

namespace AgendamentoPsicologico.Api.Authorization
{
    public class AdminPsicologoRequirement : IAuthorizationRequirement { }

    // Admin = e-mail de login do psicólogo cadastrado no banco, com e-mail verificado pelo Google
    public class AdminPsicologoHandler : AuthorizationHandler<AdminPsicologoRequirement>
    {
        private readonly IPsicologoRepository _repository;
        private readonly AgendaOptions _agenda;

        public AdminPsicologoHandler(IPsicologoRepository repository, AgendaOptions agenda)
        {
            _repository = repository;
            _agenda = agenda;
        }

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminPsicologoRequirement requirement)
        {
            var email = context.User.FindFirst(ClaimTypes.Email)?.Value;
            var verificado = context.User.FindFirst("email_verified")?.Value == "true";
            if (string.IsNullOrEmpty(email) || !verificado)
                return;

            var psicologo = await _repository.ObterPorIdAsync(_agenda.PsicologoId);

            // Sem e-mail de login cadastrado ninguém é admin (fail-closed)
            if (psicologo != null && !string.IsNullOrWhiteSpace(psicologo.EmailLogin)
                && string.Equals(psicologo.EmailLogin, email, StringComparison.OrdinalIgnoreCase))
                context.Succeed(requirement);
        }
    }
}
