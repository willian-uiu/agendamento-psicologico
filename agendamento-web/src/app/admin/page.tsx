import Link from "next/link";
import { format } from "date-fns";
import { ptBR } from "date-fns/locale";
import {
  ArrowRight,
  Calendar,
  CalendarClock,
  CheckCircle2,
  ClipboardPen,
  Clock,
  Users,
  Video,
  Wallet,
  XCircle,
} from "lucide-react";
import { apiAdmin, ConsultaPendenteAdmin, exigirAdmin, FaturamentoResumo } from "@/lib/admin";
import { formatarData, formatarDataHora, formatarHora, formatarMoeda } from "@/lib/api";
import { Alert } from "@/components/ui/Alert";
import { Badge } from "@/components/ui/Badge";
import { buttonClasses } from "@/components/ui/Button";
import { EmptyState } from "@/components/ui/EmptyState";

type EventoAgenda = {
  id: string;
  titulo: string;
  inicio: string | null;
  fim: string | null;
  diaInteiro: boolean;
  linkVideochamada: string | null;
};
type Metricas = { agendadas: number; realizadas: number; canceladas: number };
type PacienteRecente = { pacienteId: string; nome: string; ultimaSessao: string; status: string };

export default async function DashboardPsicologo() {
  await exigirAdmin();

  const [
    eventosGoogle,
    metricasAtendimento,
    pacientesRecentes,
    faturamentoMes,
    pendenciasAbertas,
    consultasPendentes,
  ] = await Promise.all([
    obterAgendaDoDia(),
    obterMetricas(),
    obterPacientesRecentes(),
    obterFaturamentoMes(),
    obterPendenciasAbertas(),
    obterConsultasPendentes(),
  ]);

  const dataHojeFormatada = format(new Date(), "EEEE, d 'de' MMMM", { locale: ptBR });

  return (
    <div className="space-y-7">
      <header className="flex flex-col sm:flex-row sm:items-end sm:justify-between gap-4">
        <div>
          <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted capitalize">
            {dataHojeFormatada}
          </p>
          <h1 className="font-serif text-3xl font-semibold tracking-tight text-ink mt-1">
            Visão Geral
          </h1>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Link href="/admin/faturamento" className={buttonClasses({ variant: "secondary", size: "sm" })}>
            <Wallet className="h-4 w-4" aria-hidden="true" />
            Faturamento e Receita Saúde
          </Link>
        </div>
      </header>

      {/* Alerta de pendências abertas */}
      {pendenciasAbertas > 0 && (
        <Alert
          variant="amber"
          title={
            pendenciasAbertas === 1
              ? "Há 1 pendência aguardando sua atenção"
              : `Há ${pendenciasAbertas} pendências aguardando sua atenção`
          }
        >
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
            <p>Verifique casos de remarcação, estorno ou falhas de notificação para manter a agenda em dia.</p>
            <Link
              href="/admin/pendencias"
              className={buttonClasses({ variant: "primary", size: "sm", className: "self-start sm:self-auto shrink-0" })}
            >
              Resolver pendências
              <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
            </Link>
          </div>
        </Alert>
      )}

      {/* Faixa unificada de KPIs */}
      <section aria-labelledby="metricas-title" className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-4">
        <h2 id="metricas-title" className="sr-only">
          Resumo de atendimentos e financeiro
        </h2>

        <div className="rounded-2xl border border-line bg-surface p-5 shadow-xs space-y-3">
          <div className="flex items-center justify-between text-ink-muted">
            <span className="text-xs font-semibold uppercase tracking-wide">Agendadas (semana)</span>
            <Calendar className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
          </div>
          <p className="font-serif text-3xl font-semibold text-ink tabular-nums">
            {metricasAtendimento.agendadas}
          </p>
        </div>

        <div className="rounded-2xl border border-line bg-surface p-5 shadow-xs space-y-3">
          <div className="flex items-center justify-between text-ink-muted">
            <span className="text-xs font-semibold uppercase tracking-wide">Realizadas (semana)</span>
            <CheckCircle2 className="h-4 w-4 text-sage-text" aria-hidden="true" />
          </div>
          <p className="font-serif text-3xl font-semibold text-sage-text tabular-nums">
            {metricasAtendimento.realizadas}
          </p>
        </div>

        <div className="rounded-2xl border border-line bg-surface p-5 shadow-xs space-y-3">
          <div className="flex items-center justify-between text-ink-muted">
            <span className="text-xs font-semibold uppercase tracking-wide">Cancelamentos</span>
            <XCircle className="h-4 w-4 text-danger-text" aria-hidden="true" />
          </div>
          <p
            className={`font-serif text-3xl font-semibold tabular-nums ${
              metricasAtendimento.canceladas > 0 ? "text-danger-text" : "text-ink"
            }`}
          >
            {metricasAtendimento.canceladas}
          </p>
        </div>

        <Link
          href="/admin/faturamento"
          className="group rounded-2xl border border-sage-border bg-sage-soft/75 p-5 shadow-xs space-y-2 transition-colors hover:bg-sage-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
        >
          <div className="flex items-center justify-between text-sage-text">
            <span className="text-xs font-semibold uppercase tracking-wide">Faturado no mês</span>
            <Wallet className="h-4 w-4" aria-hidden="true" />
          </div>
          <p className="font-serif text-3xl font-semibold text-sage-text tabular-nums">
            {formatarMoeda(faturamentoMes.total)}
          </p>
          <p className="text-xs text-sage-text/90 flex items-center justify-between">
            <span className="tabular-nums">
              {faturamentoMes.quantidadeSessoesPagas}{" "}
              {faturamentoMes.quantidadeSessoesPagas === 1 ? "sessão paga" : "sessões pagas"}
            </span>
            <span className="inline-flex items-center gap-1 font-semibold group-hover:translate-x-0.5 transition-transform">
              Detalhes <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
            </span>
          </p>
        </Link>
      </section>

      {/* Reservas aguardando pagamento */}
      {consultasPendentes.length > 0 && (
        <section
          aria-labelledby="pendentes-pagamento-title"
          className="rounded-2xl border border-amber-border/80 bg-surface p-5 sm:p-6 shadow-xs space-y-4"
        >
          <div className="flex flex-wrap items-center justify-between gap-2 pb-3 border-b border-line">
            <div className="flex items-center gap-2">
              <Clock className="h-5 w-5 text-amber-text" aria-hidden="true" />
              <h2 id="pendentes-pagamento-title" className="font-serif text-lg font-semibold text-ink">
                Reservas aguardando pagamento
              </h2>
            </div>
            <Badge variant="amber" className="tabular-nums">
              {consultasPendentes.length} {consultasPendentes.length === 1 ? "reserva ativa" : "reservas ativas"}
            </Badge>
          </div>

          <ul className="divide-y divide-line/70">
            {consultasPendentes.map((p) => (
              <li
                key={p.consultaId}
                className="py-3 first:pt-0 last:pb-0 flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3"
              >
                <div className="min-w-0 space-y-0.5">
                  <p className="font-semibold text-sm text-ink truncate">{p.nomePaciente}</p>
                  <p className="text-xs text-ink-muted tabular-nums">
                    Sessão: {formatarDataHora(p.dataHora)} ({p.duracaoMinutos} min) ·{" "}
                    <strong className="text-ink">{formatarMoeda(p.valor)}</strong> · Expira às{" "}
                    {formatarHora(p.expiraEm)}
                  </p>
                </div>
                <Link
                  href={`/admin/pacientes/${p.pacienteId}#consultas`}
                  className={buttonClasses({ variant: "secondary", size: "sm", className: "self-start sm:self-auto shrink-0" })}
                >
                  Gerenciar pagamento
                  <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
                </Link>
              </li>
            ))}
          </ul>
        </section>
      )}

      {/* Operação clínica do dia */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
        {/* Agenda de Hoje */}
        <section
          aria-labelledby="agenda-title"
          className="lg:col-span-5 rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-4"
        >
          <div className="flex items-center justify-between gap-2 pb-3 border-b border-line">
            <div className="flex items-center gap-2">
              <CalendarClock className="h-5 w-5 text-ink-secondary" aria-hidden="true" />
              <h2 id="agenda-title" className="font-serif text-xl font-semibold text-ink">
                Agenda de Hoje
              </h2>
            </div>
            <Badge variant="brand" className="tabular-nums">
              {eventosGoogle.length} {eventosGoogle.length === 1 ? "sessão" : "sessões"}
            </Badge>
          </div>

          {eventosGoogle.length > 0 ? (
            <ol className="space-y-3">
              {eventosGoogle.map((evento) => (
                <li
                  key={evento.id}
                  className="rounded-xl border border-line bg-surface-subtle/60 p-4 space-y-2.5"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="inline-flex items-center rounded-lg bg-surface border border-line px-2.5 py-1 text-xs font-bold text-ink tabular-nums">
                      {evento.inicio && !evento.diaInteiro ? formatarHora(evento.inicio) : "Dia inteiro"}
                      {evento.fim && !evento.diaInteiro ? ` – ${formatarHora(evento.fim)}` : ""}
                    </span>

                    {evento.linkVideochamada && evento.linkVideochamada.startsWith("https://") && (
                      <a
                        href={evento.linkVideochamada}
                        target="_blank"
                        rel="noopener noreferrer"
                        aria-label={`Entrar na videochamada: ${evento.titulo} (abre em nova aba)`}
                        className={buttonClasses({ variant: "sage", size: "sm", className: "h-8 px-2.5 text-xs" })}
                      >
                        <Video className="h-3.5 w-3.5" aria-hidden="true" />
                        Entrar na sala
                      </a>
                    )}
                  </div>
                  <p className="font-medium text-ink text-sm">{evento.titulo}</p>
                </li>
              ))}
            </ol>
          ) : (
            <EmptyState
              icon={<CalendarClock className="h-5 w-5" aria-hidden="true" />}
              title="Dia livre na agenda"
              description="Nenhuma consulta agendada para hoje no Google Calendar."
              className="py-8"
            />
          )}
        </section>

        {/* Pacientes Recentes */}
        <section
          aria-labelledby="pacientes-title"
          className="lg:col-span-7 rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-4"
        >
          <div className="flex items-center justify-between gap-3 pb-3 border-b border-line">
            <div className="flex items-center gap-2">
              <Users className="h-5 w-5 text-ink-secondary" aria-hidden="true" />
              <h2 id="pacientes-title" className="font-serif text-xl font-semibold text-ink">
                Pacientes Recentes
              </h2>
            </div>
            <Link
              href="/admin/pacientes"
              className="inline-flex items-center gap-1 text-sm font-medium text-ink-secondary hover:text-ink underline-offset-4 hover:underline rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
            >
              Ver todos
              <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
            </Link>
          </div>

          {pacientesRecentes.length === 0 ? (
            <EmptyState
              icon={<Users className="h-5 w-5" aria-hidden="true" />}
              title="Nenhum paciente recente"
              description="Assim que os primeiros atendimentos forem agendados, os pacientes aparecerão aqui."
              className="py-8"
            />
          ) : (
            <>
              {/* Cards no mobile */}
              <ul className="space-y-2.5 md:hidden">
                {pacientesRecentes.map((paciente) => (
                  <li
                    key={paciente.pacienteId}
                    className="rounded-xl border border-line bg-surface-subtle/50 p-3.5 flex items-center justify-between gap-3"
                  >
                    <div className="min-w-0">
                      <Link
                        href={`/admin/pacientes/${paciente.pacienteId}`}
                        className="font-semibold text-sm text-ink hover:underline truncate block"
                      >
                        {paciente.nome}
                      </Link>
                      <p className="text-xs text-ink-muted tabular-nums mt-0.5">
                        Última sessão: {formatarData(paciente.ultimaSessao)}
                      </p>
                    </div>
                    <Link
                      href={`/admin/pacientes/${paciente.pacienteId}#evolucoes`}
                      aria-label={`Evolução clínica de ${paciente.nome}`}
                      className={buttonClasses({ variant: "secondary", size: "sm", className: "shrink-0" })}
                    >
                      <ClipboardPen className="h-3.5 w-3.5" aria-hidden="true" />
                      Prontuário
                    </Link>
                  </li>
                ))}
              </ul>

              {/* Tabela no desktop */}
              <div className="hidden md:block overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="text-xs uppercase tracking-wide border-b border-line text-ink-muted">
                      <th scope="col" className="pb-3 font-semibold">Paciente</th>
                      <th scope="col" className="pb-3 font-semibold">Última sessão</th>
                      <th scope="col" className="pb-3 font-semibold text-right">Acesso rápido</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pacientesRecentes.map((paciente) => (
                      <tr key={paciente.pacienteId} className="border-b border-line/60 last:border-none">
                        <td className="py-3.5 pr-4">
                          <Link
                            href={`/admin/pacientes/${paciente.pacienteId}`}
                            className="font-medium text-sm text-ink hover:text-ink-secondary underline-offset-4 hover:underline rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                          >
                            {paciente.nome}
                          </Link>
                        </td>
                        <td className="py-3.5 pr-4 text-sm text-ink-muted tabular-nums">
                          {formatarData(paciente.ultimaSessao)}
                        </td>
                        <td className="py-3.5 text-right">
                          <Link
                            href={`/admin/pacientes/${paciente.pacienteId}#evolucoes`}
                            aria-label={`Evolução clínica de ${paciente.nome}`}
                            className={buttonClasses({ variant: "secondary", size: "sm" })}
                          >
                            <ClipboardPen className="h-3.5 w-3.5" aria-hidden="true" />
                            Evolução clínica
                          </Link>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </section>
      </div>
    </div>
  );
}

async function obterAgendaDoDia(): Promise<EventoAgenda[]> {
  try {
    const res = await apiAdmin("/api/admin/agenda-hoje");
    return res.ok ? await res.json() : [];
  } catch {
    return [];
  }
}

async function obterPacientesRecentes(): Promise<PacienteRecente[]> {
  try {
    const res = await apiAdmin("/api/Agendamentos/pacientes-recentes");
    return res.ok ? await res.json() : [];
  } catch {
    return [];
  }
}

async function obterMetricas(): Promise<Metricas> {
  try {
    const res = await apiAdmin("/api/Agendamentos/metricas-semanais");
    return res.ok ? await res.json() : { agendadas: 0, realizadas: 0, canceladas: 0 };
  } catch {
    return { agendadas: 0, realizadas: 0, canceladas: 0 };
  }
}

async function obterPendenciasAbertas(): Promise<number> {
  try {
    const res = await apiAdmin("/api/admin/pendencias/contagem");
    return res.ok ? (await res.json()).abertas : 0;
  } catch {
    return 0;
  }
}

async function obterConsultasPendentes(): Promise<ConsultaPendenteAdmin[]> {
  try {
    const res = await apiAdmin("/api/admin/consultas/pendentes");
    return res.ok ? await res.json() : [];
  } catch {
    return [];
  }
}

async function obterFaturamentoMes(): Promise<FaturamentoResumo> {
  const hoje = format(new Date(), "yyyy-MM-dd");
  const vazio: FaturamentoResumo = {
    periodo: "mes",
    dataInicio: hoje,
    dataFim: hoje,
    granularidade: "dia",
    total: 0,
    quantidadeSessoesPagas: 0,
    ticketMedio: 0,
    serie: [],
    detalhes: [],
  };

  try {
    const res = await apiAdmin("/api/admin/faturamento?periodo=mes");
    return res.ok ? await res.json() : vazio;
  } catch {
    return vazio;
  }
}
