import type { Metadata } from "next";
import Link from "next/link";
import { ArrowLeft, Lock, ShieldCheck } from "lucide-react";
import { SERVER_API_URL } from "@/lib/api";
import ThemeToggle from "@/app/components/ThemeToggle";
import { BrandMark } from "@/components/ui/BrandMark";
import { Alert } from "@/components/ui/Alert";
import { BotaoEntrarGoogle } from "@/app/entrar/BotaoEntrarGoogle";

export const metadata: Metadata = {
  title: "Entrar",
  description: "Acesse com sua conta Google para agendar ou gerenciar suas consultas.",
};

type PerfilResumo = { nomeExibicao: string; crp: string };

async function obterPerfil(): Promise<PerfilResumo | null> {
  try {
    const res = await fetch(`${SERVER_API_URL}/api/psicologo/perfil`, { next: { revalidate: 300 } });
    return res.ok ? ((await res.json()) as PerfilResumo) : null;
  } catch {
    return null;
  }
}

function sanitizarCallbackUrl(url?: string): string {
  if (!url || !url.startsWith("/") || url.startsWith("//")) return "/";
  return url;
}

const mensagensErro: Record<string, string> = {
  OAuthAccountNotLinked: "Esta conta não pôde ser vinculada. Tente novamente com a conta Google usada no cadastro.",
  OAuthCallback: "Não foi possível concluir o login com o Google. Tente novamente.",
  AccessDenied: "Acesso cancelado ou negado pelo Google.",
};

export default async function EntrarPage({
  searchParams,
}: {
  searchParams: Promise<{ callbackUrl?: string; error?: string }>;
}) {
  const [params, perfil] = await Promise.all([searchParams, obterPerfil()]);
  const callbackUrl = sanitizarCallbackUrl(params.callbackUrl);
  const erroMsg = params.error
    ? (mensagensErro[params.error] ?? "Não foi possível realizar o login. Tente novamente.")
    : null;

  return (
    <div className="min-h-screen flex flex-col bg-canvas">
      <header className="mx-auto flex w-full max-w-5xl items-center justify-between px-4 sm:px-6 py-4">
        <Link
          href="/"
          className="inline-flex items-center gap-2 text-sm font-medium text-ink-secondary hover:text-ink transition-colors rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
        >
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          Voltar para a agenda
        </Link>
        <ThemeToggle />
      </header>

      <main className="flex flex-1 items-center justify-center px-4 py-8">
        <div className="w-full max-w-md rounded-3xl border border-line bg-surface p-7 sm:p-9 shadow-[0_6px_24px_rgba(15,23,42,0.06)] space-y-6 animate-fade-in">
          <div className="space-y-4">
            <BrandMark
              titulo={perfil?.nomeExibicao ?? "Consultório de Psicologia"}
              subtitulo={perfil?.crp ? `CRP ${perfil.crp}` : "Atendimento psicológico"}
            />

            <div className="space-y-1.5 pt-2">
              <h1 className="font-serif text-2xl sm:text-3xl font-semibold tracking-tight text-ink">
                Acesse sua conta
              </h1>
              <p className="text-sm text-ink-muted leading-relaxed">
                {callbackUrl.startsWith("/admin")
                  ? "Entre com a conta Google do consultório para acessar o painel administrativo."
                  : "Use sua conta Google para consultar seus valores, confirmar horários e acompanhar suas sessões."}
              </p>
            </div>
          </div>

          {erroMsg && <Alert variant="danger">{erroMsg}</Alert>}

          <div className="space-y-4">
            <BotaoEntrarGoogle callbackUrl={callbackUrl} />

            <div className="rounded-2xl border border-line bg-surface-subtle/60 p-3.5 space-y-2 text-xs text-ink-muted">
              <p className="flex items-start gap-2">
                <Lock className="h-3.5 w-3.5 shrink-0 mt-0.5 text-ink-secondary" aria-hidden="true" />
                <span>Usamos o Google apenas para identificação (nome, e-mail e foto). Não acessamos sua agenda nem seus arquivos.</span>
              </p>
              <p className="flex items-start gap-2">
                <ShieldCheck className="h-3.5 w-3.5 shrink-0 mt-0.5 text-sage-text" aria-hidden="true" />
                <span>
                  Seus dados são protegidos com criptografia conforme nossa{" "}
                  <Link
                    href="/privacidade"
                    className="font-medium text-ink-secondary underline underline-offset-4 hover:text-ink"
                  >
                    Política de Privacidade
                  </Link>
                  .
                </span>
              </p>
            </div>
          </div>
        </div>
      </main>
    </div>
  );
}
