using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AgendamentoPsicologico.Api.Middlewares
{
    // Converte exceções de domínio em ProblemDetails; as demais seguem para o 500 genérico (sem ex.Message)
    public class DomainExceptionHandler : IExceptionHandler
    {
        private readonly IProblemDetailsService _problemDetailsService;

        public DomainExceptionHandler(IProblemDetailsService problemDetailsService)
        {
            _problemDetailsService = problemDetailsService;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (exception is not DomainValidationException)
                return false;

            var (status, title) = exception switch
            {
                HorarioIndisponivelException => (StatusCodes.Status409Conflict, "Horário indisponível"),
                CadastroIncompletoException => (StatusCodes.Status422UnprocessableEntity, "Cadastro incompleto"),
                PacienteDesativadoException => (StatusCodes.Status403Forbidden, "Cadastro desativado"),
                _ => (StatusCodes.Status400BadRequest, "Requisição inválida")
            };

            httpContext.Response.StatusCode = status;
            return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Status = status,
                    Title = title,
                    Detail = exception.Message
                }
            });
        }
    }
}
