import type { Metadata } from "next";
import Link from "next/link";
import { ArrowLeft, ShieldCheck } from "lucide-react";
import { SERVER_API_URL } from "@/lib/api";
import ThemeToggle from "@/app/components/ThemeToggle";
import { BrandMark } from "@/components/ui/BrandMark";
import { Alert } from "@/components/ui/Alert";

export const metadata: Metadata = {
  title: "Política de Privacidade",
  description: "Como os seus dados pessoais são tratados no agendamento de consultas.",
};

type PerfilPublico = { nomeExibicao: string; crp: string };

async function obterPerfil(): Promise<PerfilPublico | null> {
  try {
    const res = await fetch(`${SERVER_API_URL}/api/psicologo/perfil`, { next: { revalidate: 300 } });
    return res.ok ? await res.json() : null;
  } catch {
    return null;
  }
}

const secoesIndice = [
  { id: "controlador", titulo: "1. Responsável pelos dados" },
  { id: "dados", titulo: "2. Dados coletados" },
  { id: "finalidade", titulo: "3. Finalidade e base legal" },
  { id: "compartilhamento", titulo: "4. Compartilhamento" },
  { id: "seguranca", titulo: "5. Segurança e criptografia" },
  { id: "prazo", titulo: "6. Prazo de guarda" },
  { id: "direitos", titulo: "7. Seus direitos" },
  { id: "alteracoes", titulo: "8. Alterações" },
];

export default async function PrivacidadePage() {
  const perfil = await obterPerfil();
  const controlador = perfil
    ? `${perfil.nomeExibicao} (CRP ${perfil.crp})`
    : "o(a) psicólogo(a) responsável pelo consultório";
  const rascunho = process.env.NODE_ENV === "development";

  const tituloSecao = "font-serif text-xl font-semibold text-ink scroll-mt-24";
  const texto = "text-sm sm:text-base text-ink/90 leading-relaxed";
  const lista = "list-disc pl-5 space-y-1.5 text-sm sm:text-base text-ink/90 leading-relaxed";

  return (
    <div className="min-h-screen bg-canvas flex flex-col">
      <header className="sticky top-0 z-20 border-b border-line bg-surface/90 backdrop-blur-md">
        <div className="mx-auto flex max-w-4xl items-center justify-between gap-3 px-4 sm:px-6 py-3.5">
          <Link
            href="/"
            className="inline-flex items-center gap-2 text-sm font-medium text-ink-secondary hover:text-ink transition-colors rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            <ArrowLeft className="h-4 w-4" aria-hidden="true" />
            Voltar ao agendamento
          </Link>
          <ThemeToggle />
        </div>
      </header>

      <main className="mx-auto w-full max-w-4xl flex-1 px-4 sm:px-6 py-8 sm:py-10">
        <article className="rounded-3xl border border-line bg-surface p-6 sm:p-10 shadow-[0_2px_10px_rgba(15,23,42,0.04)] space-y-8">
          {rascunho && (
            <Alert variant="amber" title="Rascunho (visível apenas em desenvolvimento)">
              Este texto é um modelo inicial e deve ser revisado juridicamente antes da publicação definitiva. Confira o
              prazo de guarda de prontuários nas normas atuais do CFP e o canal oficial de contato do consultório.
            </Alert>
          )}

          <header className="space-y-4 border-b border-line pb-6">
            <BrandMark
              compacto
              titulo={perfil?.nomeExibicao ?? "Consultório de Psicologia"}
              subtitulo={perfil?.crp ? `CRP ${perfil.crp}` : undefined}
            />
            <div className="space-y-2 pt-1">
              <h1 className="font-serif text-3xl sm:text-4xl font-semibold tracking-tight text-ink">
                Política de Privacidade
              </h1>
              <p className="inline-flex items-center gap-2 text-sm text-ink-muted">
                <ShieldCheck className="h-4 w-4 text-sage-text shrink-0" aria-hidden="true" />
                Em conformidade com a Lei Geral de Proteção de Dados (Lei nº 13.709/2018 — LGPD).
              </p>
            </div>
          </header>

          {/* Índice rápido */}
          <nav aria-label="Índice da política" className="rounded-2xl border border-line bg-surface-subtle/60 p-4">
            <p className="text-xs font-semibold uppercase tracking-wider text-ink-muted mb-2.5">Nesta página</p>
            <ol className="grid grid-cols-1 sm:grid-cols-2 gap-x-4 gap-y-1.5 text-sm">
              {secoesIndice.map((s) => (
                <li key={s.id}>
                  <a
                    href={`#${s.id}`}
                    className="text-ink-secondary hover:text-ink underline-offset-4 hover:underline rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                  >
                    {s.titulo}
                  </a>
                </li>
              ))}
            </ol>
          </nav>

          <div className="space-y-8">
            <section id="controlador" className="space-y-2.5">
              <h2 className={tituloSecao}>1. Quem é responsável pelos seus dados</h2>
              <p className={texto}>
                O responsável pelo tratamento dos seus dados (controlador) é <strong className="font-semibold text-ink">{controlador}</strong>. Este
                site é usado para agendar consultas, receber o pagamento e organizar o atendimento psicológico.
              </p>
            </section>

            <section id="dados" className="space-y-2.5">
              <h2 className={tituloSecao}>2. Quais dados coletamos</h2>
              <ul className={lista}>
                <li><strong>Da sua conta Google:</strong> nome, e-mail e foto de perfil, usados para identificar você no login.</li>
                <li><strong>Do cadastro:</strong> CPF, telefone (WhatsApp), data de nascimento, endereço e um contato de emergência.</li>
                <li><strong>Do agendamento:</strong> datas e horários das consultas, valor e situação do pagamento.</li>
                <li><strong>Do atendimento:</strong> registros clínicos (evolução das sessões) feitos pelo(a) psicólogo(a).</li>
              </ul>
              <p className={texto}>Não coletamos dados de cartão: o pagamento é feito via Pix, processado pelo Mercado Pago.</p>
            </section>

            <section id="finalidade" className="space-y-2.5">
              <h2 className={tituloSecao}>3. Para que usamos e com qual base legal</h2>
              <ul className={lista}>
                <li>Agendar, confirmar e lembrar você das consultas, e emitir a cobrança — para executar o serviço contratado.</li>
                <li>Entrar em contato em caso de remarcação, cancelamento ou emergência.</li>
                <li>
                  Manter o registro clínico do atendimento. Dados de saúde são <strong>dados sensíveis</strong> e são tratados
                  para a prestação do atendimento psicológico e cumprimento das obrigações profissionais do(a) psicólogo(a),
                  com o seu consentimento dado no cadastro.
                </li>
              </ul>
            </section>

            <section id="compartilhamento" className="space-y-2.5">
              <h2 className={tituloSecao}>4. Com quem compartilhamos</h2>
              <p className={texto}>Apenas o estritamente necessário para o serviço funcionar:</p>
              <ul className={lista}>
                <li><strong>Google:</strong> login e agenda do(a) psicólogo(a), onde a consulta é registrada com o seu nome.</li>
                <li><strong>Mercado Pago:</strong> nome, e-mail e valor, para gerar e confirmar o Pix.</li>
                <li><strong>Serviço de e-mail:</strong> para enviar a confirmação e o convite da consulta.</li>
              </ul>
              <p className={texto}>Seus registros clínicos nunca são compartilhados com nenhum desses serviços.</p>
            </section>

            <section id="seguranca" className="space-y-2.5">
              <h2 className={tituloSecao}>5. Como protegemos</h2>
              <p className={texto}>
                CPF, telefone, endereço, contato de emergência e registros clínicos são guardados com criptografia. O acesso
                ao painel do consultório é restrito ao(à) psicólogo(a), com autenticação via conta Google.
              </p>
            </section>

            <section id="prazo" className="space-y-2.5">
              <h2 className={tituloSecao}>6. Por quanto tempo guardamos</h2>
              <p className={texto}>
                Os registros do atendimento psicológico são guardados pelo prazo mínimo exigido pelas normas do Conselho
                Federal de Psicologia (CFP). Os demais dados são mantidos enquanto você tiver cadastro ativo ou pelo tempo
                necessário para cumprir obrigações legais.
              </p>
            </section>

            <section id="direitos" className="space-y-2.5">
              <h2 className={tituloSecao}>7. Seus direitos</h2>
              <p className={texto}>Você pode, a qualquer momento, solicitar:</p>
              <ul className={lista}>
                <li>confirmação de que tratamos seus dados e acesso a eles;</li>
                <li>correção de dados incompletos ou desatualizados;</li>
                <li>informação sobre com quem seus dados foram compartilhados;</li>
                <li>revogação do consentimento e eliminação dos dados, respeitados os prazos de guarda obrigatórios;</li>
                <li>portabilidade dos dados.</li>
              </ul>
              <p className={texto}>
                Para exercer seus direitos ou tirar dúvidas, fale diretamente com o consultório pelos canais informados no
                agendamento.
              </p>
            </section>

            <section id="alteracoes" className="space-y-2.5">
              <h2 className={tituloSecao}>8. Alterações nesta política</h2>
              <p className={texto}>
                Esta política pode ser atualizada periodicamente. Mudanças relevantes serão comunicadas no site ou por e-mail.
              </p>
            </section>
          </div>
        </article>
      </main>
    </div>
  );
}
