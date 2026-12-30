using System;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices.Emails
{
    public sealed record EmailIdentidade(
        string NomePsicologo,
        string? Crp,
        string? FrontendUrl,
        string? LogoClaroUrlConfigurada = null,
        string? LogoEscuroUrlConfigurada = null)
    {
        public string NomeExibicaoSeguro =>
            string.IsNullOrWhiteSpace(NomePsicologo) ? "Consultório de Psicologia" : NomePsicologo.Trim();

        public string? BaseUrlSegura => SanitizarUrlHttp(FrontendUrl, removerBarraFinal: true);

        public string? LogoClaroUrl => SanitizarUrlHttp(LogoClaroUrlConfigurada);
        public string? LogoEscuroUrl => SanitizarUrlHttp(LogoEscuroUrlConfigurada) ?? LogoClaroUrl;
        public string? PortalUrl => BaseUrlSegura;
        public string? AdminUrl => BaseUrlSegura is { } b ? $"{b}/admin" : null;
        public string? PrivacidadeUrl => BaseUrlSegura is { } b ? $"{b}/privacidade" : null;

        private static string? SanitizarUrlHttp(string? url, bool removerBarraFinal = false)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            var limpa = url.Trim();
            if (removerBarraFinal)
                limpa = limpa.TrimEnd('/');

            return Uri.TryCreate(limpa, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                ? limpa
                : null;
        }
    }

    public sealed record EmailConteudo(
        string Assunto,
        string Html,
        string TextoPlano,
        string? AnexoIcs = null);
}
