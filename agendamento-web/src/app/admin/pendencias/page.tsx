import Link from "next/link";
import { AlertTriangle, CheckCircle2, Clock, MailWarning, Wallet } from "lucide-react";
import { apiAdmin, exigirAdmin } from "@/lib/admin";
import { formatarDataHora, formatarMoeda } from "@/lib/api";
import { rotuloStatusConsulta } from "../ui";
import AcoesPendencia from "./AcoesPendencia";
import { Alert } from "@/components/ui/Alert";
import { Badge } from "@/components/ui/Badge";
import { EmptyState } from "@/components/ui/EmptyState";
import { cn } from "@/lib/cn";

type Pendencia = {
  id: string;
  tipo: "PagaSemHorario" | "FalhaAgendaGoogle" | "FalhaEmailPaciente" | "ConsultaCanceladaPaga";
  descricao: string;
  criadaEm: string;
  resolvidaEm: string | null;
  resolvidaPor: string | null;
  observacao: string | null;
  consultaId: string;
  pacienteId: string | null;
  nomePaciente: string | null;
  emailPaciente: string | null;
  dataHora: string | null;
  duracaoMinutos: number | null;
  valor: number | null;
  statusConsulta: string | null;
};

const rotuloTipo: Record<Pendencia["tipo"], string> = {
  PagaSemHorario: "Pagamento recebido sem horário",
  FalhaAgendaGoogle: "Falha no Google Agenda",
  FalhaEmailPaciente: "Falha ao enviar e-mail ao paciente",
  ConsultaCanceladaPaga: "Consulta paga cancelada — verificar estorno",
};

export default async function PendenciasPage({ searchParams }: { searchParams: Promise<{ status?: string }> }) {
  await exigirAdmin();
  const { status } = await searchParams;
  const resolvidas = status === "resolvidas";

  const res = await apiAdmin(`/api/admin/pendencias${resolvidas ? "?status=resolvidas" : ""}`);
  const pendencias: Pendencia[] | null = res.ok ? await res.json() : null;

  const abaClass = (ativa: boolean) =>
    cn(
      "inline-flex items-center gap-2 rounded-lg px-4 py-2 text-sm font-medium transition-all",
      "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
      ativa ? "bg-surface text-ink shadow-xs" : "text-ink-secondary hover:text-ink"
    );

  return (
    <div className="space-y-6">
      <header>
        <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted">Acompanhamento operacional</p>
        <h1 className="font-serif text-3xl font-semibold tracking-tight text-ink mt-1">Pendências</h1>
        <p className="text-sm text-ink-muted mt-1.5">
          Situações que exigem sua ação: pagamentos sem horário, estornos e falhas no Google Agenda ou e-mail.
        </p>
      </header>

      <nav
        aria-label="Filtrar pendências"
        className="inline-flex items-center gap-1 rounded-xl border border-line bg-surface-subtle p-1"
      >
        <Link href="/admin/pendencias" aria-current={!resolvidas ? "page" : undefined} className={abaClass(!resolvidas)}>
          <AlertTriangle className="h-4 w-4" aria-hidden="true" />
          Abertas
        </Link>
        <Link
          href="/admin/pendencias?status=resolvidas"
          aria-current={resolvidas ? "page" : undefined}
          className={abaClass(resolvidas)}
        >
          <CheckCircle2 className="h-4 w-4" aria-hidden="true" />
          Resolvidas
        </Link>
      </nav>

      {!pendencias ? (
        <Alert variant="danger" title="Erro ao carregar pendências">
          Não foi possível carregar as pendências (HTTP {res.status}).
        </Alert>
      ) : pendencias.length === 0 ? (
        <EmptyState
          icon={
            resolvidas ? (
              <Clock className="h-5 w-5" aria-hidden="true" />
            ) : (
              <CheckCircle2 className="h-5 w-5 text-sage-text" aria-hidden="true" />
            )
          }
          title={resolvidas ? "Nenhuma pendência resolvida ainda" : "Tudo em dia por aqui"}
          description={
            resolvidas
              ? "As pendências concluídas aparecerão neste histórico para auditoria."
              : "Nenhuma pendência aberta aguardando sua atenção no momento."
          }
        />
      ) : (
        <ul className="space-y-4">
          {pendencias.map((p) => {
            const financeiraAberta =
              (p.tipo === "PagaSemHorario" || p.tipo === "ConsultaCanceladaPaga") && !p.resolvidaEm;
            return (
              <li
                key={p.id}
                className={cn(
                  "rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs",
                  financeiraAberta && "border-l-4 border-l-amber-solid"
                )}
              >
                <article aria-labelledby={`pendencia-${p.id}`} className="space-y-4">
                  <header className="flex flex-wrap items-start justify-between gap-3">
                    <div className="flex items-start gap-3">
                      <span
                        aria-hidden="true"
                        className={cn(
                          "mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl border",
                          p.resolvidaEm
                            ? "bg-sage-soft text-sage-text border-sage-border"
                            : financeiraAberta
                              ? "bg-amber-soft text-amber-text border-amber-border"
                              : "bg-surface-subtle text-ink-secondary border-line"
                        )}
                      >
                        {p.resolvidaEm ? (
                          <CheckCircle2 className="h-4 w-4" />
                        ) : financeiraAberta ? (
                          <Wallet className="h-4 w-4" />
                        ) : (
                          <MailWarning className="h-4 w-4" />
                        )}
                      </span>
                      <div>
                        <h2 id={`pendencia-${p.id}`} className="font-serif text-lg font-semibold text-ink">
                          {rotuloTipo[p.tipo]}
                        </h2>
                        <p className="text-xs text-ink-muted tabular-nums mt-0.5">
                          Aberta em {formatarDataHora(p.criadaEm)}
                        </p>
                      </div>
                    </div>

                    {p.statusConsulta && (
                      <Badge variant={financeiraAberta ? "amber" : "outline"}>
                        {rotuloStatusConsulta[p.statusConsulta] ?? p.statusConsulta}
                      </Badge>
                    )}
                  </header>

                  <p className="text-sm text-ink leading-relaxed">{p.descricao}</p>

                  <dl className="grid grid-cols-1 sm:grid-cols-3 gap-3 rounded-xl border border-line bg-surface-subtle/55 p-3.5 text-sm">
                    <div>
                      <dt className="text-xs font-medium text-ink-muted">Paciente</dt>
                      <dd className="font-semibold text-ink mt-0.5">
                        {p.pacienteId ? (
                          <Link
                            href={`/admin/pacientes/${p.pacienteId}`}
                            className="text-ink hover:text-ink-secondary underline-offset-4 hover:underline rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                          >
                            {p.nomePaciente}
                          </Link>
                        ) : (
                          "—"
                        )}
                        {p.emailPaciente && (
                          <span className="block text-xs font-normal text-ink-muted truncate">{p.emailPaciente}</span>
                        )}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs font-medium text-ink-muted">Horário da consulta</dt>
                      <dd className="font-semibold tabular-nums text-ink mt-0.5">
                        {p.dataHora ? formatarDataHora(p.dataHora) : "—"}
                        {p.duracaoMinutos ? ` · ${p.duracaoMinutos} min` : ""}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs font-medium text-ink-muted">Valor pago</dt>
                      <dd className="font-semibold tabular-nums text-ink mt-0.5">
                        {p.valor != null ? formatarMoeda(p.valor) : "—"}
                      </dd>
                    </div>
                  </dl>

                  {p.resolvidaEm ? (
                    <p className="text-xs sm:text-sm pt-3 border-t border-line text-ink-muted">
                      Resolvida em <span className="tabular-nums">{formatarDataHora(p.resolvidaEm)}</span> por{" "}
                      <strong className="font-medium text-ink">{p.resolvidaPor}</strong>
                      {p.observacao ? ` — ${p.observacao}` : ""}
                    </p>
                  ) : (
                    <AcoesPendencia id={p.id} tipo={p.tipo} nomePaciente={p.nomePaciente ?? "o paciente"} />
                  )}
                </article>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
