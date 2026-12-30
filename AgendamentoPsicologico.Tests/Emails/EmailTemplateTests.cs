using System;
using System.IO;
using System.Linq;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices;
using AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices.Emails;
using MimeKit;

namespace AgendamentoPsicologico.Tests.Emails
{
    public class EmailTemplateTests
    {
        private static readonly TimeZoneInfo FusoSp = new AgendaOptions { TimeZone = "America/Sao_Paulo" }.ObterFusoHorario();

        private static readonly EmailIdentidade IdentidadePadrao = new(
            "Dra. Maria Exemplo",
            "06/123456",
            "https://agendamento.exemplo.local/");

        private static DateTime DataFuturaUtc(int diasAFrente, int horaUtc) =>
            DateTime.UtcNow.Date.AddDays(diasAFrente).AddHours(horaUtc);

        [Fact]
        public void Confirmacao_cartao_credito_renderiza_design_system_forma_real_sem_mencionar_pix()
        {
            var dataUtc = DataFuturaUtc(10, 18); // 15:00 BRT
            var consulta = new Consulta(
                Guid.NewGuid(), "Maria Oliveira", "maria@teste.local", Guid.NewGuid(), dataUtc, 180m, 50);
            consulta.RegistrarPagamento(FormaPagamento.CartaoCredito, parcelas: 3);
            consulta.ConfirmarAgendamento();

            var ics = SmtpEmailService.GerarIcs(consulta, IdentidadePadrao);
            var email = EmailTemplateBuilder.CriarConfirmacao(consulta, FusoSp, IdentidadePadrao, ics);

            Assert.Contains("Olá, Maria!", email.Html);
            Assert.DoesNotContain("Oliveira", email.Html); // LGPD: apenas primeiro nome
            Assert.Contains("15:00 (horário de Brasília)", email.Html);
            Assert.Contains("50 minutos", email.Html);
            Assert.Contains("Cartão de crédito (3×)", email.Html);
            Assert.Contains("Cartão de crédito (3×)", email.TextoPlano);
            Assert.DoesNotContain("via Pix", email.Html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("via Pix", email.TextoPlano, StringComparison.OrdinalIgnoreCase);

            // Design System neutro, cabeçalho tipográfico padrão (sem imagem quebrada), Dark Mode, políticas e rodapé LGPD
            Assert.Contains("#f8fafc", email.Html);
            Assert.Contains("#1f5c45", email.Html);
            Assert.Contains("prefers-color-scheme: dark", email.Html);
            Assert.DoesNotContain("<img ", email.Html);
            Assert.Contains("Dra. Maria Exemplo", email.Html);
            Assert.Contains("CRP 06/123456", email.Html);
            Assert.Contains("https://agendamento.exemplo.local/privacidade", email.Html);
            Assert.Contains("2 horas de antecedência", email.Html);
            Assert.Contains("12 horas de antecedência", email.Html);
            Assert.NotNull(email.AnexoIcs);
        }

        [Fact]
        public void Confirmacao_com_logos_configurados_renderiza_imagens_claro_e_escuro()
        {
            var identidadeComLogo = new EmailIdentidade(
                "Dra. Maria Exemplo",
                "06/123456",
                "https://agendamento.exemplo.local/",
                "https://agendamento.exemplo.local/images/logo-email.png",
                "https://agendamento.exemplo.local/images/logo-email-dark.png");

            var consulta = new Consulta(
                Guid.NewGuid(), "Lucas Pereira", "lucas@teste.local", Guid.NewGuid(), DataFuturaUtc(10, 18), 150m, 50);
            consulta.RegistrarPagamento(FormaPagamento.Pix);
            consulta.ConfirmarAgendamento();

            var ics = SmtpEmailService.GerarIcs(consulta, identidadeComLogo);
            var email = EmailTemplateBuilder.CriarConfirmacao(consulta, FusoSp, identidadeComLogo, ics);

            Assert.Contains("https://agendamento.exemplo.local/images/logo-email.png", email.Html);
            Assert.Contains("https://agendamento.exemplo.local/images/logo-email-dark.png", email.Html);
        }

        [Theory]
        [InlineData(FormaPagamento.Pix, null, "Pix")]
        [InlineData(FormaPagamento.CartaoCredito, 1, "Cartão de crédito")]
        [InlineData(FormaPagamento.CartaoCredito, 6, "Cartão de crédito (6×)")]
        [InlineData(FormaPagamento.PixManual, null, "Pix (confirmado pelo consultório)")]
        [InlineData(FormaPagamento.CartaoManual, null, "Cartão (confirmado pelo consultório)")]
        [InlineData(FormaPagamento.DinheiroTransferencia, null, "Dinheiro / Transferência")]
        [InlineData(FormaPagamento.OutroManual, null, "Confirmado pelo consultório")]
        [InlineData(FormaPagamento.NaoInformada, null, "Confirmado")]
        public void FormatarFormaPagamento_traduz_todos_os_meios_corretamente(
            FormaPagamento forma, int? parcelas, string esperado)
        {
            Assert.Equal(esperado, EmailTemplateBuilder.FormatarFormaPagamento(forma, parcelas));
        }

        [Fact]
        public void Reagendamento_exibe_horario_anterior_e_novo_e_ics_incrementa_sequence()
        {
            var original = DataFuturaUtc(10, 14); // 11:00 BRT
            var novo = DataFuturaUtc(12, 19);     // 16:00 BRT
            var agora = original.AddDays(-2);

            var consulta = new Consulta(
                Guid.NewGuid(), "Carlos Souza", "carlos@teste.local", Guid.NewGuid(), original, 150m, 50);
            consulta.RegistrarPagamento(FormaPagamento.Pix);
            consulta.ConfirmarAgendamento();
            consulta.Reagendar(novo, "carlos@teste.local", porAdmin: false, agora);

            var ics = SmtpEmailService.GerarIcs(consulta, IdentidadePadrao);
            var email = EmailTemplateBuilder.CriarReagendamento(consulta, FusoSp, IdentidadePadrao, ics);

            var anteriorLocal = TimeZoneInfo.ConvertTimeFromUtc(original, FusoSp);
            Assert.Contains($"{anteriorLocal:dd/MM/yyyy} às 11:00", email.Html);
            Assert.Contains("line-through", email.Html);
            Assert.Contains("16:00 (horário de Brasília)", email.Html);
            Assert.Contains($"UID:{consulta.Id}", ics);
            Assert.Contains("SEQUENCE:1", ics);
        }

        [Fact]
        public void PagamentoSemHorario_e_Cancelamento_respeitam_forma_de_pagamento_e_flag_estavaPaga()
        {
            var dataUtc = DataFuturaUtc(15, 17);
            var consulta = new Consulta(
                Guid.NewGuid(), "Ana Lima", "ana@teste.local", Guid.NewGuid(), dataUtc, 150m, 50);
            consulta.RegistrarPagamento(FormaPagamento.CartaoCredito, parcelas: 2);
            consulta.ConfirmarAgendamento();
            consulta.Cancelar("ana@teste.local", "Imprevisto no trabalho", porAdmin: false, dataUtc.AddDays(-2));

            var semHorario = EmailTemplateBuilder.CriarPagamentoSemHorario(consulta, FusoSp, IdentidadePadrao);
            Assert.Contains("Cartão de crédito (2×)", semHorario.Html);
            Assert.DoesNotContain("via Pix", semHorario.Html, StringComparison.OrdinalIgnoreCase);

            var cancelamentoPago = EmailTemplateBuilder.CriarCancelamento(consulta, estavaPaga: true, FusoSp, IdentidadePadrao);
            Assert.Contains("Sobre o valor já pago", cancelamentoPago.Html);
            Assert.Contains("Cartão de crédito (2×)", cancelamentoPago.Html);
            Assert.Contains("Imprevisto no trabalho", cancelamentoPago.Html);

            var cancelamentoNaoPago = EmailTemplateBuilder.CriarCancelamento(consulta, estavaPaga: false, FusoSp, IdentidadePadrao);
            Assert.DoesNotContain("Sobre o valor já pago", cancelamentoNaoPago.Html);
        }

        [Fact]
        public void Campos_dinamicos_sao_escapados_contra_injecao_de_html_e_url_invalida_e_ignorada()
        {
            var dataUtc = DataFuturaUtc(20, 15);
            var consulta = new Consulta(
                Guid.NewGuid(),
                "<script>alert(1)</script> João",
                "joao@teste.local",
                Guid.NewGuid(),
                dataUtc,
                150m,
                50);
            consulta.Cancelar("joao@teste.local", "<img src=x onerror=alert(2)> & \"teste\"", porAdmin: true, dataUtc.AddDays(-1));

            var identidadeMaliciosa = new EmailIdentidade(
                "<b>Dra. Maria</b>",
                "06/123456",
                "javascript:alert(3)",
                "javascript:alert(4)");

            var email = EmailTemplateBuilder.CriarCancelamento(consulta, estavaPaga: false, FusoSp, identidadeMaliciosa);

            Assert.DoesNotContain("<script>", email.Html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<img src=x", email.Html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("javascript:alert", email.Html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", email.Html);
            Assert.Contains("&lt;img src=x onerror=alert(2)&gt;", email.Html);
            Assert.Contains("&lt;b&gt;Dra. Maria&lt;/b&gt;", email.Html);
        }

        [Fact]
        public void AvisoPsicologo_gera_layout_compacto_com_link_admin_e_escape_html()
        {
            var email = EmailTemplateBuilder.CriarAvisoPsicologo(
                "Pendência no consultório",
                "Linha 1 <script>x</script>\n\nLinha 2 importante",
                IdentidadePadrao);

            Assert.Equal("Pendência no consultório", email.Assunto);
            Assert.Contains("Aviso do painel", email.Html);
            Assert.Contains("&lt;script&gt;x&lt;/script&gt;", email.Html);
            Assert.Contains("Linha 2 importante", email.Html);
            Assert.Contains("https://agendamento.exemplo.local/admin", email.Html);
            Assert.Contains("Abrir Painel Admin", email.TextoPlano);
        }

        [Fact]
        public void ConstruirMimeMessage_gera_multipart_alternative_mais_anexo_ics_valido_via_mailkit()
        {
            var dataUtc = DataFuturaUtc(25, 18);
            var consulta = new Consulta(
                Guid.NewGuid(), "Beatriz Costa", "bia@teste.local", Guid.NewGuid(), dataUtc, 160m, 50);
            consulta.RegistrarPagamento(FormaPagamento.Pix);
            consulta.ConfirmarAgendamento();

            var ics = SmtpEmailService.GerarIcs(consulta, IdentidadePadrao);
            var conteudo = EmailTemplateBuilder.CriarConfirmacao(consulta, FusoSp, IdentidadePadrao, ics);

            var mime = SmtpEmailService.ConstruirMimeMessage(
                "agendamento@exemplo.local",
                "Dra. Maria Exemplo",
                "contato@exemplo.local",
                "bia@teste.local",
                conteudo);

            Assert.Equal(conteudo.Assunto, mime.Subject);
            Assert.Equal("agendamento@exemplo.local", mime.From.Mailboxes.Single().Address);
            Assert.Equal("contato@exemplo.local", mime.ReplyTo.Mailboxes.Single().Address);
            Assert.Equal("bia@teste.local", mime.To.Mailboxes.Single().Address);

            // Com anexo .ics: raiz é multipart/mixed contendo multipart/alternative + text/calendar
            var mixed = Assert.IsType<Multipart>(mime.Body);
            Assert.Equal("mixed", mixed.ContentType.MediaSubtype);

            var alternative = Assert.IsType<MultipartAlternative>(mixed[0]);
            Assert.Contains("Olá, Beatriz!", alternative.TextBody);
            Assert.Contains("<!DOCTYPE html>", alternative.HtmlBody);

            var anexo = Assert.IsAssignableFrom<MimePart>(mime.Attachments.Single());
            Assert.Equal("convite.ics", anexo.FileName);
            Assert.Equal("text", anexo.ContentType.MediaType);
            Assert.Equal("calendar", anexo.ContentType.MediaSubtype);
            Assert.Equal("REQUEST", anexo.ContentType.Parameters["method"]);

            Assert.NotNull(anexo.Content);
            using var ms = new MemoryStream();
            anexo.Content!.DecodeTo(ms);
            var textoIcs = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            Assert.Contains($"UID:{consulta.Id}", textoIcs);
            Assert.Contains("BEGIN:VEVENT", textoIcs);
        }

        [Fact]
        public void ConstruirMimeMessage_sem_ics_gera_multipart_alternative_puro()
        {
            var conteudo = EmailTemplateBuilder.CriarAvisoPsicologo("Alerta", "Corpo teste", IdentidadePadrao);
            var mime = SmtpEmailService.ConstruirMimeMessage(
                "agendamento@exemplo.local",
                "Consultório",
                null,
                "psi@teste.local",
                conteudo);

            var alternative = Assert.IsType<MultipartAlternative>(mime.Body);
            Assert.False(string.IsNullOrWhiteSpace(alternative.TextBody));
            Assert.False(string.IsNullOrWhiteSpace(alternative.HtmlBody));
            Assert.Empty(mime.Attachments);
            Assert.Empty(mime.ReplyTo);
        }
    }
}
