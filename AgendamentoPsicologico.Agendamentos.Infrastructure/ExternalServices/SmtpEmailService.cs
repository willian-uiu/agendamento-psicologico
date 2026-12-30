using System;
using System.Text;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices.Emails;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices
{
    public class SmtpEmailService : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SmtpEmailService> _logger;
        private readonly AgendaOptions _agenda;
        private readonly PsicologoAtual? _psicologoAtual;

        public SmtpEmailService(
            IConfiguration configuration,
            ILogger<SmtpEmailService> logger,
            AgendaOptions agenda,
            PsicologoAtual? psicologoAtual = null)
        {
            _configuration = configuration;
            _logger = logger;
            _agenda = agenda;
            _psicologoAtual = psicologoAtual;
        }

        public async Task EnviarEmailConfirmacaoAsync(Consulta consulta)
        {
            var identidade = await ObterIdentidadeAsync();
            var conteudo = EmailTemplateBuilder.CriarConfirmacao(
                consulta,
                _agenda.ObterFusoHorario(),
                identidade,
                GerarIcs(consulta, identidade));

            await EnviarAsync(consulta.EmailPaciente, conteudo);
            _logger.LogInformation("[E-mail SMTP] Confirmação enviada para a consulta {ConsultaId}", consulta.Id);
        }

        public async Task EnviarEmailReagendamentoAsync(Consulta consulta)
        {
            var identidade = await ObterIdentidadeAsync();
            var conteudo = EmailTemplateBuilder.CriarReagendamento(
                consulta,
                _agenda.ObterFusoHorario(),
                identidade,
                GerarIcs(consulta, identidade));

            await EnviarAsync(consulta.EmailPaciente, conteudo);
            _logger.LogInformation("[E-mail SMTP] Confirmação de reagendamento enviada para a consulta {ConsultaId}", consulta.Id);
        }

        public async Task EnviarEmailPagamentoSemHorarioAsync(Consulta consulta)
        {
            var identidade = await ObterIdentidadeAsync();
            var conteudo = EmailTemplateBuilder.CriarPagamentoSemHorario(
                consulta,
                _agenda.ObterFusoHorario(),
                identidade);

            await EnviarAsync(consulta.EmailPaciente, conteudo);
            _logger.LogInformation("[E-mail SMTP] Aviso de pagamento sem horário enviado para a consulta {ConsultaId}", consulta.Id);
        }

        public async Task EnviarEmailCancelamentoAsync(Consulta consulta, bool estavaPaga)
        {
            var identidade = await ObterIdentidadeAsync();
            var conteudo = EmailTemplateBuilder.CriarCancelamento(
                consulta,
                estavaPaga,
                _agenda.ObterFusoHorario(),
                identidade);

            await EnviarAsync(consulta.EmailPaciente, conteudo);
            _logger.LogInformation("[E-mail SMTP] Aviso de cancelamento enviado para a consulta {ConsultaId}", consulta.Id);
        }

        public async Task EnviarAvisoPsicologoAsync(string destinatario, string assunto, string corpo)
        {
            var identidade = await ObterIdentidadeAsync();
            var conteudo = EmailTemplateBuilder.CriarAvisoPsicologo(assunto, corpo, identidade);

            await EnviarAsync(destinatario, conteudo);
        }

        // Método exposto internamente para validar a árvore MIME (multipart/mixed + multipart/alternative + .ics) em testes
        internal static MimeMessage ConstruirMimeMessage(
            string remetenteEmail,
            string remetenteNome,
            string? replyTo,
            string destinatario,
            EmailConteudo conteudo)
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(remetenteNome, remetenteEmail));
            message.To.Add(MailboxAddress.Parse(destinatario));

            if (!string.IsNullOrWhiteSpace(replyTo))
                message.ReplyTo.Add(MailboxAddress.Parse(replyTo));

            message.Subject = conteudo.Assunto;

            var builder = new BodyBuilder
            {
                TextBody = conteudo.TextoPlano,
                HtmlBody = conteudo.Html
            };

            if (!string.IsNullOrWhiteSpace(conteudo.AnexoIcs))
            {
                var contentType = ContentType.Parse("text/calendar; charset=utf-8; method=REQUEST");
                builder.Attachments.Add("convite.ics", Encoding.UTF8.GetBytes(conteudo.AnexoIcs), contentType);
            }

            message.Body = builder.ToMessageBody();
            return message;
        }

        private async Task<EmailIdentidade> ObterIdentidadeAsync()
        {
            string? nome = null;
            string? crp = null;

            if (_psicologoAtual != null)
            {
                try
                {
                    var psicologo = await _psicologoAtual.ObterAsync();
                    if (!string.IsNullOrWhiteSpace(psicologo.NomeExibicao))
                        nome = psicologo.NomeExibicao;
                    if (!string.IsNullOrWhiteSpace(psicologo.Crp))
                        crp = psicologo.Crp;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Não foi possível obter perfil do psicólogo para assinatura do e-mail; usando fallback.");
                }
            }

            nome ??= _configuration["Smtp:FromName"];
            if (string.IsNullOrWhiteSpace(nome))
                nome = "Consultório de Psicologia";

            var frontendUrl = _configuration["Frontend:Url"];
            var logoClaroUrl = _configuration["Email:LogoClaroUrl"];
            var logoEscuroUrl = _configuration["Email:LogoEscuroUrl"];
            return new EmailIdentidade(nome, crp, frontendUrl, logoClaroUrl, logoEscuroUrl);
        }

        // Lança em caso de falha: quem chama (fila de tarefas) decide se tenta de novo
        private async Task EnviarAsync(string destinatario, EmailConteudo conteudo)
        {
            var host = _configuration["Smtp:Host"];
            if (string.IsNullOrWhiteSpace(host))
                host = "smtp.gmail.com";

            var porta = int.TryParse(_configuration["Smtp:Port"], out var p) && p > 0 ? p : 587;
            var remetente = _configuration["Smtp:Email"];
            var usuario = _configuration["Smtp:Username"];
            if (string.IsNullOrWhiteSpace(usuario))
                usuario = remetente;
            var senha = _configuration["Smtp:Password"];
            var nomeRemetente = _configuration["Smtp:FromName"];
            if (string.IsNullOrWhiteSpace(nomeRemetente))
                nomeRemetente = "Consultório de Psicologia";
            var replyTo = _configuration["Smtp:ReplyTo"];

            if (string.IsNullOrEmpty(remetente) || string.IsNullOrEmpty(usuario) || string.IsNullOrEmpty(senha))
                throw new InvalidOperationException("Credenciais SMTP não configuradas ('Smtp:Email' e 'Smtp:Password').");

            var message = ConstruirMimeMessage(remetente, nomeRemetente, replyTo, destinatario, conteudo);

            using var client = new SmtpClient();
            var opcoesSsl = porta == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable;
            await client.ConnectAsync(host, porta, opcoesSsl);
            await client.AuthenticateAsync(usuario, senha);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }

        internal static string GerarIcs(Consulta consulta, EmailIdentidade identidade)
        {
            var dtStart = consulta.DataHora.ToUniversalTime().ToString("yyyyMMddTHHmmssZ");
            var dtEnd = consulta.DataFim.ToUniversalTime().ToString("yyyyMMddTHHmmssZ");
            var summary = $"Consulta Psicológica — {identidade.NomeExibicaoSeguro}"
                .Replace("\r", string.Empty)
                .Replace("\n", string.Empty);

            return $"BEGIN:VCALENDAR\r\n" +
                   $"VERSION:2.0\r\n" +
                   $"PRODID:-//Agendamento Psicologico//BR\r\n" +
                   $"METHOD:REQUEST\r\n" +
                   $"BEGIN:VEVENT\r\n" +
                   $"UID:{consulta.Id}\r\n" +
                   $"SEQUENCE:{consulta.QuantidadeReagendamentos}\r\n" +
                   $"DTSTAMP:{DateTime.UtcNow:yyyyMMddTHHmmssZ}\r\n" +
                   $"DTSTART:{dtStart}\r\n" +
                   $"DTEND:{dtEnd}\r\n" +
                   $"SUMMARY:{summary}\r\n" +
                   $"DESCRIPTION:Consulta psicológica confirmada.\r\n" +
                   $"END:VEVENT\r\n" +
                   $"END:VCALENDAR\r\n";
        }
    }
}
