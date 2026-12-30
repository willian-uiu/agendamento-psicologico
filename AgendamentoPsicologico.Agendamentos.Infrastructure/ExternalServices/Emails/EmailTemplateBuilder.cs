using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices.Emails
{
    // Gera e-mails HTML table-based com CSS inline + fallback text/plain alinhados ao Design System neutro
    // (Slate #f8fafc, Branco #ffffff, Azul Petróleo #1e3a5f, Verde Sálvia #1f5c45), compatíveis com Gmail, Outlook e Apple Mail.
    public static class EmailTemplateBuilder
    {
        private enum TomDestaque
        {
            Salvia,
            Ambar,
            Terracota,
            Marca
        }

        private sealed record LinhaResumo(string Rotulo, string Valor, bool Riscado = false);

        private sealed record BlocoAviso(string Titulo, string Texto, TomDestaque Tom);

        private sealed record BotaoCta(string Rotulo, string Url, TomDestaque Tom);

        public static EmailConteudo CriarConfirmacao(
            Consulta consulta,
            TimeZoneInfo fuso,
            EmailIdentidade identidade,
            string ics)
        {
            var dataLocal = ConverterFuso(consulta.DataHora, fuso);
            var dataFormatada = FormatarDataCompleta(dataLocal);
            var horaFormatada = $"{dataLocal:HH:mm} (horário de Brasília)";
            var primeiroNome = ExtrairPrimeiroNome(consulta.NomePaciente);
            var formaPagamento = FormatarFormaPagamento(consulta.FormaPagamento, consulta.Parcelas);

            var resumo = new List<LinhaResumo>
            {
                new("Data", dataFormatada),
                new("Horário", horaFormatada),
                new("Duração", $"{consulta.DuracaoMinutos} minutos"),
                new("Pagamento", formaPagamento)
            };

            var avisoPolitica = new BlocoAviso(
                "Precisa alterar sua sessão?",
                "Pelo portal, você pode reagendar online com pelo menos 2 horas de antecedência (1× por sessão) ou cancelar com pelo menos 12 horas de antecedência.",
                TomDestaque.Salvia);

            var paragrafos = new[]
            {
                $"Olá, {primeiroNome}!",
                "Sua consulta psicológica está confirmada. Anexamos o convite (convite.ics) para você adicionar o horário diretamente à sua agenda."
            };

            var botao = identidade.PortalUrl is { } url
                ? new BotaoCta("Acessar Minhas Consultas", url, TomDestaque.Salvia)
                : null;

            var assunto = "Confirmação de agendamento — Consulta Psicológica";
            var preheader = $"Consulta confirmada para {dataLocal:dd/MM/yyyy} às {dataLocal:HH:mm} ({formaPagamento}).";

            var html = RenderizarDocumento(
                identidade,
                preheader,
                badge: "Consulta confirmada",
                tomBadge: TomDestaque.Salvia,
                titulo: "Seu agendamento está confirmado",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: avisoPolitica,
                cta: botao,
                compacto: false);

            var texto = MontarTextoPlano(
                identidade,
                titulo: "SEU AGENDAMENTO ESTÁ CONFIRMADO",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: avisoPolitica,
                cta: botao);

            return new EmailConteudo(assunto, html, texto, ics);
        }

        public static EmailConteudo CriarReagendamento(
            Consulta consulta,
            TimeZoneInfo fuso,
            EmailIdentidade identidade,
            string ics)
        {
            var novaDataLocal = ConverterFuso(consulta.DataHora, fuso);
            var primeiroNome = ExtrairPrimeiroNome(consulta.NomePaciente);

            var resumo = new List<LinhaResumo>();
            if (consulta.DataHoraAnterior.HasValue)
            {
                var anteriorLocal = ConverterFuso(consulta.DataHoraAnterior.Value, fuso);
                resumo.Add(new("Horário anterior", $"{anteriorLocal:dd/MM/yyyy} às {anteriorLocal:HH:mm}", Riscado: true));
            }
            resumo.Add(new("Nova data", FormatarDataCompleta(novaDataLocal)));
            resumo.Add(new("Novo horário", $"{novaDataLocal:HH:mm} (horário de Brasília)"));
            resumo.Add(new("Duração", $"{consulta.DuracaoMinutos} minutos"));

            var paragrafos = new[]
            {
                $"Olá, {primeiroNome}!",
                "O horário da sua consulta foi atualizado. Anexamos o novo convite (convite.ics) para atualizar o compromisso automaticamente na sua agenda."
            };

            var botao = identidade.PortalUrl is { } url
                ? new BotaoCta("Acessar Minhas Consultas", url, TomDestaque.Marca)
                : null;

            var assunto = "Reagendamento confirmado — Consulta Psicológica";
            var preheader = $"Sua consulta foi movida para {novaDataLocal:dd/MM/yyyy} às {novaDataLocal:HH:mm}.";

            var html = RenderizarDocumento(
                identidade,
                preheader,
                badge: "Horário atualizado",
                tomBadge: TomDestaque.Ambar,
                titulo: "Sua consulta foi reagendada",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: null,
                cta: botao,
                compacto: false);

            var texto = MontarTextoPlano(
                identidade,
                titulo: "SUA CONSULTA FOI REAGENDADA",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: null,
                cta: botao);

            return new EmailConteudo(assunto, html, texto, ics);
        }

        public static EmailConteudo CriarPagamentoSemHorario(
            Consulta consulta,
            TimeZoneInfo fuso,
            EmailIdentidade identidade)
        {
            var dataLocal = ConverterFuso(consulta.DataHora, fuso);
            var primeiroNome = ExtrairPrimeiroNome(consulta.NomePaciente);
            var formaPagamento = FormatarFormaPagamento(consulta.FormaPagamento, consulta.Parcelas);

            var resumo = new List<LinhaResumo>
            {
                new("Horário solicitado", $"{dataLocal:dd/MM/yyyy} às {dataLocal:HH:mm}"),
                new("Duração", $"{consulta.DuracaoMinutos} minutos"),
                new("Pagamento recebido", formaPagamento)
            };

            var aviso = new BlocoAviso(
                "Próximos passos",
                "Não se preocupe: seu pagamento está registrado. O consultório entrará em contato para definirmos um novo horário ou realizar a devolução integral do valor.",
                TomDestaque.Ambar);

            var paragrafos = new[]
            {
                $"Olá, {primeiroNome}!",
                $"Recebemos seu pagamento ({formaPagamento}), mas ele foi confirmado após o prazo de reserva e o horário escolhido não está mais disponível na agenda."
            };

            var botao = identidade.PortalUrl is { } url
                ? new BotaoCta("Ver status no portal", url, TomDestaque.Marca)
                : null;

            var assunto = "Recebemos seu pagamento — Vamos remarcar sua consulta";
            var preheader = "Seu pagamento foi recebido, mas o horário expirou. Vamos remarcar ou estornar.";

            var html = RenderizarDocumento(
                identidade,
                preheader,
                badge: "Aguardando remarcação",
                tomBadge: TomDestaque.Ambar,
                titulo: "Recebemos seu pagamento",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: aviso,
                cta: botao,
                compacto: false);

            var texto = MontarTextoPlano(
                identidade,
                titulo: "RECEBEMOS SEU PAGAMENTO — VAMOS REMARCAR",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: aviso,
                cta: botao);

            return new EmailConteudo(assunto, html, texto);
        }

        public static EmailConteudo CriarCancelamento(
            Consulta consulta,
            bool estavaPaga,
            TimeZoneInfo fuso,
            EmailIdentidade identidade)
        {
            var dataLocal = ConverterFuso(consulta.DataHora, fuso);
            var primeiroNome = ExtrairPrimeiroNome(consulta.NomePaciente);

            var resumo = new List<LinhaResumo>
            {
                new("Sessão cancelada", $"{dataLocal:dd/MM/yyyy} às {dataLocal:HH:mm}"),
                new("Duração", $"{consulta.DuracaoMinutos} minutos")
            };

            if (!string.IsNullOrWhiteSpace(consulta.MotivoCancelamento))
                resumo.Add(new("Motivo informado", consulta.MotivoCancelamento.Trim()));

            BlocoAviso? avisoEstorno = null;
            if (estavaPaga)
            {
                var forma = FormatarFormaPagamento(consulta.FormaPagamento, consulta.Parcelas);
                avisoEstorno = new BlocoAviso(
                    "Sobre o valor já pago",
                    $"Como o pagamento ({forma}) já havia sido confirmado, o consultório entrará em contato para combinar o estorno ou o reagendamento.",
                    TomDestaque.Ambar);
            }

            var paragrafos = new[]
            {
                $"Olá, {primeiroNome}!",
                "Confirmamos o cancelamento da sua consulta. Quando quiser escolher um novo horário, a agenda online continua disponível."
            };

            var botao = identidade.PortalUrl is { } url
                ? new BotaoCta("Escolher novo horário", url, TomDestaque.Marca)
                : null;

            var assunto = "Cancelamento de consulta — Consultório de Psicologia";
            var preheader = $"Sua consulta de {dataLocal:dd/MM/yyyy} às {dataLocal:HH:mm} foi cancelada.";

            var html = RenderizarDocumento(
                identidade,
                preheader,
                badge: "Consulta cancelada",
                tomBadge: TomDestaque.Terracota,
                titulo: "Sua consulta foi cancelada",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: avisoEstorno,
                cta: botao,
                compacto: false);

            var texto = MontarTextoPlano(
                identidade,
                titulo: "SUA CONSULTA FOI CANCELADA",
                paragrafos: paragrafos,
                resumo: resumo,
                aviso: avisoEstorno,
                cta: botao);

            return new EmailConteudo(assunto, html, texto);
        }

        public static EmailConteudo CriarAvisoPsicologo(
            string assunto,
            string corpo,
            EmailIdentidade identidade)
        {
            var paragrafos = (corpo ?? string.Empty)
                .Replace("\r\n", "\n")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (paragrafos.Length == 0)
                paragrafos = ["Há uma nova atualização registrada no sistema de agendamento."];

            var botao = identidade.AdminUrl is { } url
                ? new BotaoCta("Abrir Painel Admin", url, TomDestaque.Marca)
                : null;

            var html = RenderizarDocumento(
                identidade,
                preheader: paragrafos[0],
                badge: "Aviso do painel",
                tomBadge: TomDestaque.Marca,
                titulo: assunto,
                paragrafos: paragrafos,
                resumo: Array.Empty<LinhaResumo>(),
                aviso: null,
                cta: botao,
                compacto: true);

            var texto = MontarTextoPlano(
                identidade,
                titulo: assunto,
                paragrafos: paragrafos,
                resumo: Array.Empty<LinhaResumo>(),
                aviso: null,
                cta: botao);

            return new EmailConteudo(assunto, html, texto);
        }

        public static string FormatarFormaPagamento(FormaPagamento forma, int? parcelas) => forma switch
        {
            FormaPagamento.Pix => "Pix",
            FormaPagamento.CartaoCredito => parcelas is > 1
                ? $"Cartão de crédito ({parcelas}×)"
                : "Cartão de crédito",
            FormaPagamento.PixManual => "Pix (confirmado pelo consultório)",
            FormaPagamento.CartaoManual => "Cartão (confirmado pelo consultório)",
            FormaPagamento.DinheiroTransferencia => "Dinheiro / Transferência",
            FormaPagamento.OutroManual => "Confirmado pelo consultório",
            _ => "Confirmado"
        };

        private static string RenderizarDocumento(
            EmailIdentidade identidade,
            string preheader,
            string badge,
            TomDestaque tomBadge,
            string titulo,
            IReadOnlyList<string> paragrafos,
            IReadOnlyList<LinhaResumo> resumo,
            BlocoAviso? aviso,
            BotaoCta? cta,
            bool compacto)
        {
            var sb = new StringBuilder(4096);
            var (badgeBg, badgeBorder, badgeText) = CoresBadge(tomBadge);
            var espacoExterno = compacto ? "24px 12px" : "32px 14px";
            var paddingCard = compacto ? "26px 24px" : "34px 30px";

            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"pt-BR\" xmlns=\"http://www.w3.org/1999/xhtml\">");
            sb.AppendLine("<head>");
            sb.AppendLine("  <meta charset=\"utf-8\">");
            sb.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
            sb.AppendLine("  <meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
            sb.AppendLine("  <meta name=\"color-scheme\" content=\"light dark\">");
            sb.AppendLine("  <meta name=\"supported-color-schemes\" content=\"light dark\">");
            sb.AppendLine($"  <title>{Enc(titulo)}</title>");
            sb.AppendLine("  <style>");
            sb.AppendLine("    :root { color-scheme: light dark; supported-color-schemes: light dark; }");
            sb.AppendLine("    body { margin: 0; padding: 0; background-color: #f8fafc; color: #0f172a; -webkit-text-size-adjust: 100%; -ms-text-size-adjust: 100%; }");
            sb.AppendLine("    table { border-collapse: collapse; mso-table-lspace: 0pt; mso-table-rspace: 0pt; }");
            sb.AppendLine("    img { border: 0; height: auto; line-height: 100%; outline: none; text-decoration: none; }");
            sb.AppendLine("    .dark-img { display: none !important; max-height: 0 !important; overflow: hidden !important; }");
            sb.AppendLine("    @media (prefers-color-scheme: dark) {");
            sb.AppendLine("      body, .email-bg { background-color: #0f172a !important; color: #f1f5f9 !important; }");
            sb.AppendLine("      .email-card { background-color: #162033 !important; border-color: #2e3c51 !important; }");
            sb.AppendLine("      .email-subtle { background-color: #1e293b !important; border-color: #2e3c51 !important; }");
            sb.AppendLine("      .email-ink { color: #f1f5f9 !important; }");
            sb.AppendLine("      .email-muted { color: #94a3b8 !important; }");
            sb.AppendLine("      .email-divider { border-color: #2e3c51 !important; }");
            sb.AppendLine("      .email-link { color: #7dd3fc !important; }");
            sb.AppendLine("      .light-img { display: none !important; max-height: 0 !important; overflow: hidden !important; }");
            sb.AppendLine("      .dark-img { display: inline-block !important; max-height: none !important; overflow: visible !important; }");
            sb.AppendLine("    }");
            sb.AppendLine("  </style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body class=\"email-bg\" style=\"margin:0;padding:0;background-color:#f8fafc;color:#0f172a;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;\">");

            // Preheader oculto para preview limpo na caixa de entrada
            sb.AppendLine($"  <div style=\"display:none;font-size:1px;line-height:1px;max-height:0;max-width:0;opacity:0;overflow:hidden;mso-hide:all;\">{Enc(preheader)}&#847;&zwnj;&nbsp;&#847;&zwnj;&nbsp;</div>");

            sb.AppendLine($"  <table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" class=\"email-bg\" style=\"background-color:#f8fafc;width:100%;\">");
            sb.AppendLine("    <tr>");
            sb.AppendLine($"      <td align=\"center\" style=\"padding:{espacoExterno};\">");
            sb.AppendLine("        <!--[if mso]><table role=\"presentation\" width=\"580\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr><td><![endif]-->");
            sb.AppendLine("        <table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"max-width:580px;width:100%;\">");

            // Cabeçalho com logotipo opcional (Email:LogoClaroUrl / Email:LogoEscuroUrl) ou nome em Georgia como padrão
            sb.AppendLine("          <tr>");
            sb.AppendLine("            <td align=\"center\" style=\"padding:0 0 20px 0;\">");
            if (identidade.LogoClaroUrl is { } logoClaro && identidade.LogoEscuroUrl is { } logoEscuro)
            {
                var alt = Enc($"{identidade.NomeExibicaoSeguro} — Psicologia Clínica");
                sb.AppendLine($"              <img class=\"light-img\" src=\"{Enc(logoClaro)}\" alt=\"{alt}\" width=\"156\" height=\"65\" style=\"display:inline-block;width:156px;height:65px;max-width:100%;\">");
                sb.AppendLine($"              <!--[if !mso]><!--><img class=\"dark-img\" src=\"{Enc(logoEscuro)}\" alt=\"{alt}\" width=\"156\" height=\"65\" style=\"display:none;width:156px;height:65px;max-width:100%;\"><!--<![endif]-->");
            }
            else
            {
                sb.AppendLine($"              <span class=\"email-ink\" style=\"font-family:Georgia,'Times New Roman',serif;font-size:22px;font-weight:600;color:#0f172a;letter-spacing:-0.01em;\">{Enc(identidade.NomeExibicaoSeguro)}</span>");
            }
            sb.AppendLine("            </td>");
            sb.AppendLine("          </tr>");

            // Card principal
            sb.AppendLine("          <tr>");
            sb.AppendLine($"            <td class=\"email-card\" style=\"background-color:#ffffff;border:1px solid #cbd5e1;border-radius:18px;padding:{paddingCard};\">");
            sb.AppendLine("              <table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\">");

            // Badge
            sb.AppendLine("                <tr>");
            sb.AppendLine("                  <td style=\"padding:0 0 14px 0;\">");
            sb.AppendLine($"                    <span style=\"display:inline-block;background-color:{badgeBg};border:1px solid {badgeBorder};color:{badgeText};font-size:12px;font-weight:600;line-height:1;padding:6px 12px;border-radius:999px;letter-spacing:0.01em;\">{Enc(badge)}</span>");
            sb.AppendLine("                  </td>");
            sb.AppendLine("                </tr>");

            // Título serifado
            sb.AppendLine("                <tr>");
            sb.AppendLine("                  <td style=\"padding:0 0 16px 0;\">");
            sb.AppendLine($"                    <h1 class=\"email-ink\" style=\"margin:0;font-family:Georgia,'Times New Roman',serif;font-size:{(compacto ? "21px" : "24px")};font-weight:600;line-height:1.25;color:#0f172a;letter-spacing:-0.01em;\">{Enc(titulo)}</h1>");
            sb.AppendLine("                  </td>");
            sb.AppendLine("                </tr>");

            // Parágrafos
            foreach (var p in paragrafos)
            {
                sb.AppendLine("                <tr>");
                sb.AppendLine("                  <td style=\"padding:0 0 12px 0;\">");
                sb.AppendLine($"                    <p class=\"email-ink\" style=\"margin:0;font-size:15px;line-height:1.6;color:#0f172a;\">{Enc(p)}</p>");
                sb.AppendLine("                  </td>");
                sb.AppendLine("                </tr>");
            }

            // Tabela de resumo da sessão
            if (resumo.Count > 0)
            {
                sb.AppendLine("                <tr>");
                sb.AppendLine("                  <td style=\"padding:10px 0 16px 0;\">");
                sb.AppendLine("                    <table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" class=\"email-subtle\" style=\"background-color:#f1f5f9;border:1px solid #cbd5e1;border-radius:12px;\">");
                for (var i = 0; i < resumo.Count; i++)
                {
                    var item = resumo[i];
                    var bordaTopo = i > 0 ? "border-top:1px solid #cbd5e1;" : string.Empty;
                    var estiloValor = item.Riscado
                        ? "text-decoration:line-through;color:#475569;font-weight:400;"
                        : "color:#0f172a;font-weight:600;";

                    sb.AppendLine("                      <tr>");
                    sb.AppendLine($"                        <td class=\"email-divider email-muted\" style=\"{bordaTopo}padding:11px 16px;font-size:13px;color:#475569;vertical-align:top;width:38%;\">{Enc(item.Rotulo)}</td>");
                    sb.AppendLine($"                        <td class=\"email-divider {(item.Riscado ? "email-muted" : "email-ink")}\" style=\"{bordaTopo}padding:11px 16px;font-size:14px;{estiloValor}text-align:right;vertical-align:top;\">{Enc(item.Valor)}</td>");
                    sb.AppendLine("                      </tr>");
                }
                sb.AppendLine("                    </table>");
                sb.AppendLine("                  </td>");
                sb.AppendLine("                </tr>");
            }

            // Bloco de aviso / política
            if (aviso is not null)
            {
                var (avBg, avBorder, avText) = CoresBadge(aviso.Tom);
                sb.AppendLine("                <tr>");
                sb.AppendLine("                  <td style=\"padding:0 0 18px 0;\">");
                sb.AppendLine($"                    <table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:{avBg};border:1px solid {avBorder};border-radius:12px;\">");
                sb.AppendLine("                      <tr>");
                sb.AppendLine($"                        <td style=\"padding:14px 16px;font-size:13px;line-height:1.55;color:{avText};\">");
                sb.AppendLine($"                          <strong style=\"display:block;margin-bottom:4px;font-size:13px;\">{Enc(aviso.Titulo)}</strong>");
                sb.AppendLine($"                          {Enc(aviso.Texto)}");
                sb.AppendLine("                        </td>");
                sb.AppendLine("                      </tr>");
                sb.AppendLine("                    </table>");
                sb.AppendLine("                  </td>");
                sb.AppendLine("                </tr>");
            }

            // Botão CTA bulletproof
            if (cta is not null)
            {
                var btnBg = cta.Tom == TomDestaque.Salvia ? "#1f5c45" : "#1e3a5f";
                sb.AppendLine("                <tr>");
                sb.AppendLine("                  <td align=\"center\" style=\"padding:6px 0 4px 0;\">");
                sb.AppendLine($"                    <a href=\"{Enc(cta.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\" style=\"display:inline-block;background-color:{btnBg};color:#ffffff;font-size:14px;font-weight:600;line-height:1;text-decoration:none;padding:14px 26px;border-radius:12px;\">{Enc(cta.Rotulo)}</a>");
                sb.AppendLine("                  </td>");
                sb.AppendLine("                </tr>");
            }

            sb.AppendLine("              </table>");
            sb.AppendLine("            </td>");
            sb.AppendLine("          </tr>");

            // Rodapé institucional + LGPD
            sb.AppendLine("          <tr>");
            sb.AppendLine("            <td align=\"center\" style=\"padding:20px 12px 0 12px;\">");
            var linhaCrp = !string.IsNullOrWhiteSpace(identidade.Crp)
                ? $"Psicologia Clínica · CRP {identidade.Crp.Trim()}"
                : "Atendimento Psicológico Online";
            sb.AppendLine($"              <p class=\"email-muted\" style=\"margin:0 0 4px 0;font-size:12px;font-weight:600;color:#475569;\">{Enc(identidade.NomeExibicaoSeguro)}</p>");
            sb.AppendLine($"              <p class=\"email-muted\" style=\"margin:0 0 8px 0;font-size:12px;color:#475569;\">{Enc(linhaCrp)}</p>");
            if (identidade.PrivacidadeUrl is { } privUrl)
            {
                sb.AppendLine($"              <p class=\"email-muted\" style=\"margin:0;font-size:11px;color:#475569;\"><a class=\"email-link\" href=\"{Enc(privUrl)}\" target=\"_blank\" rel=\"noopener noreferrer\" style=\"color:#1e3a5f;text-decoration:underline;\">Política de Privacidade (LGPD)</a></p>");
            }
            sb.AppendLine("            </td>");
            sb.AppendLine("          </tr>");

            sb.AppendLine("        </table>");
            sb.AppendLine("        <!--[if mso]></td></tr></table><![endif]-->");
            sb.AppendLine("      </td>");
            sb.AppendLine("    </tr>");
            sb.AppendLine("  </table>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            return sb.ToString();
        }

        private static string MontarTextoPlano(
            EmailIdentidade identidade,
            string titulo,
            IReadOnlyList<string> paragrafos,
            IReadOnlyList<LinhaResumo> resumo,
            BlocoAviso? aviso,
            BotaoCta? cta)
        {
            var sb = new StringBuilder(512);
            sb.AppendLine(titulo);
            sb.AppendLine(new string('-', Math.Min(48, Math.Max(12, titulo.Length))));
            sb.AppendLine();

            foreach (var p in paragrafos)
            {
                sb.AppendLine(p);
                sb.AppendLine();
            }

            if (resumo.Count > 0)
            {
                foreach (var item in resumo)
                    sb.AppendLine($"- {item.Rotulo}: {item.Valor}");
                sb.AppendLine();
            }

            if (aviso is not null)
            {
                sb.AppendLine($"{aviso.Titulo}:");
                sb.AppendLine(aviso.Texto);
                sb.AppendLine();
            }

            if (cta is not null)
            {
                sb.AppendLine($"{cta.Rotulo}: {cta.Url}");
                sb.AppendLine();
            }

            sb.AppendLine("--");
            sb.AppendLine(identidade.NomeExibicaoSeguro);
            if (!string.IsNullOrWhiteSpace(identidade.Crp))
                sb.AppendLine($"Psicologia Clínica | CRP {identidade.Crp.Trim()}");
            if (identidade.PrivacidadeUrl is { } privUrl)
                sb.AppendLine($"Política de Privacidade (LGPD): {privUrl}");

            return sb.ToString().TrimEnd();
        }

        private static (string Bg, string Border, string Text) CoresBadge(TomDestaque tom) => tom switch
        {
            TomDestaque.Salvia => ("#e8f4ee", "#b3d8c6", "#174735"),
            TomDestaque.Ambar => ("#fef6e4", "#e7c67c", "#7c4706"),
            TomDestaque.Terracota => ("#fdecec", "#f0b9bd", "#8c1a22"),
            _ => ("#e6eef6", "#cbd5e1", "#0f172a")
        };

        private static DateTime ConverterFuso(DateTime dataUtc, TimeZoneInfo fuso) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(dataUtc.ToUniversalTime(), DateTimeKind.Utc), fuso);

        private static string FormatarDataCompleta(DateTime dataLocal)
        {
            var texto = dataLocal.ToString("dddd, dd 'de' MMMM 'de' yyyy", Formatacao.PtBr);
            return string.IsNullOrEmpty(texto)
                ? texto
                : char.ToUpper(texto[0], Formatacao.PtBr) + texto[1..];
        }

        // Usa apenas o primeiro nome para saudação cordial sem expor nome completo desnecessariamente
        private static string ExtrairPrimeiroNome(string? nomeCompleto)
        {
            var primeiro = (nomeCompleto ?? string.Empty)
                .Trim()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

            return string.IsNullOrWhiteSpace(primeiro) ? "paciente" : primeiro;
        }

        private static readonly HtmlEncoder CodificadorHtml = HtmlEncoder.Create(UnicodeRanges.All);

        private static string Enc(string? valor) => CodificadorHtml.Encode(valor ?? string.Empty);
    }
}
