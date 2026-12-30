"use client";

import { useState, useEffect, useMemo, useCallback } from "react";
import { CalendarDays, Check, ChevronLeft, ChevronRight, Clock, RefreshCw, Sparkles, AlertCircle } from "lucide-react";
import { API_URL } from "@/lib/api";
import { cn } from "@/lib/cn";
import { Button } from "@/components/ui/Button";
import { Badge } from "@/components/ui/Badge";
import { EmptyState } from "@/components/ui/EmptyState";
import { Skeleton } from "@/components/ui/Skeleton";

export interface SeletorHorariosProps {
  horariosSelecionados: string[];
  onAlterarSelecao: (horarios: string[]) => void;
  onHorariosCarregados?: (horarios: string[]) => void;
  carregarHorarios?: () => Promise<string[]>;
  ocultarCabecalho?: boolean;
  psicologoId: string;
  idToken?: string;
  refreshKey?: number;
  duracaoMinutos?: number;
  maximoSessoes?: number;
  quantidadeMinimaPacote?: number;
  descontoPacotePercentual?: number;
  elegivelDescontoPacote?: boolean;
  duracaoMinimaDescontoPacote?: number;
}

const DIAS_SEMANA = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];

const formatarPercentual = (valor: number) =>
  Number.isInteger(valor) ? String(valor) : valor.toString().replace(".", ",");

const paraChaveDiaLocal = (iso: string) =>
  new Date(iso).toLocaleDateString("en-CA", { timeZone: "America/Sao_Paulo" }); // YYYY-MM-DD

const paraChaveMes = (chaveDia: string) => chaveDia.slice(0, 7); // YYYY-MM

function construirDiasDoMes(chaveMes: string) {
  const [anoStr, mesStr] = chaveMes.split("-");
  const ano = Number(anoStr);
  const mes = Number(mesStr) - 1; // 0-indexed
  const primeiroDia = new Date(ano, mes, 1);
  const ultimoDia = new Date(ano, mes + 1, 0);
  const offsetInicio = primeiroDia.getDay(); // 0 (Dom) - 6 (Sáb)
  const totalDias = ultimoDia.getDate();

  const celulas: Array<{ chave: string; numero: number } | null> = [];
  for (let i = 0; i < offsetInicio; i++) celulas.push(null);
  for (let dia = 1; dia <= totalDias; dia++) {
    const chave = `${ano}-${String(mes + 1).padStart(2, "0")}-${String(dia).padStart(2, "0")}`;
    celulas.push({ chave, numero: dia });
  }
  return celulas;
}

function formatarTituloMes(chaveMes: string) {
  const [anoStr, mesStr] = chaveMes.split("-");
  const dt = new Date(Number(anoStr), Number(mesStr) - 1, 1);
  const texto = dt.toLocaleDateString("pt-BR", { month: "long", year: "numeric" });
  return texto.charAt(0).toUpperCase() + texto.slice(1);
}

export default function SeletorHorarios({
  horariosSelecionados,
  onAlterarSelecao,
  onHorariosCarregados,
  carregarHorarios,
  ocultarCabecalho = false,
  psicologoId,
  idToken,
  refreshKey = 0,
  duracaoMinutos = 50,
  maximoSessoes = 10,
  quantidadeMinimaPacote = 4,
  descontoPacotePercentual = 0,
  elegivelDescontoPacote = true,
  duracaoMinimaDescontoPacote = 50,
}: SeletorHorariosProps) {
  const [horariosDisponiveis, setHorariosDisponiveis] = useState<string[]>([]);
  const [diaAtivo, setDiaAtivo] = useState<string | null>(null);
  const [mesAtivo, setMesAtivo] = useState<string | null>(null);
  const [tentativa, setTentativa] = useState(0);
  const [erroCarregamento, setErroCarregamento] = useState<string | null>(null);

  const chaveAtual = `${psicologoId}|${duracaoMinutos}|${refreshKey}|${idToken ? "auth" : "anon"}|${tentativa}`;
  const [chaveCarregada, setChaveCarregada] = useState<string | null>(null);
  const carregando = chaveCarregada !== chaveAtual;

  const recarregar = useCallback(() => {
    setErroCarregamento(null);
    setTentativa((t) => t + 1);
  }, []);

  useEffect(() => {
    let ativo = true;

    const buscar = carregarHorarios
      ? carregarHorarios()
      : (() => {
          const params = new URLSearchParams({ psicologoId });
          if (duracaoMinutos > 0) params.set("duracaoMinutos", String(duracaoMinutos));
          return fetch(`${API_URL}/api/Agendamentos/disponibilidade?${params.toString()}`, {
            headers: idToken ? { Authorization: `Bearer ${idToken}` } : undefined,
          }).then((response) => {
            if (!response.ok) throw new Error("Não foi possível carregar os horários disponíveis.");
            return response.json();
          });
        })();

    buscar
      .then((dados) => {
        if (ativo && Array.isArray(dados)) {
          setErroCarregamento(null);
          setHorariosDisponiveis(dados);
          onHorariosCarregados?.(dados);
        }
      })
      .catch((error) => {
        console.error("Erro ao carregar horários:", error);
        if (ativo) {
          setErroCarregamento(
            error instanceof Error && error.message
              ? error.message
              : "Não foi possível conectar à agenda no momento. Tente novamente em instantes."
          );
        }
      })
      .finally(() => {
        if (ativo) setChaveCarregada(chaveAtual);
      });

    return () => {
      ativo = false;
    };
  }, [psicologoId, idToken, refreshKey, duracaoMinutos, chaveAtual, onHorariosCarregados, carregarHorarios]);

  const horariosPorDia = useMemo(() => {
    return horariosDisponiveis.reduce((acc, horario) => {
      const data = paraChaveDiaLocal(horario);
      if (!acc[data]) acc[data] = [];
      acc[data].push(horario);
      return acc;
    }, {} as Record<string, string[]>);
  }, [horariosDisponiveis]);

  const diasDisponiveis = useMemo(() => Object.keys(horariosPorDia).sort(), [horariosPorDia]);

  const mesesDisponiveis = useMemo(() => {
    const set = new Set(diasDisponiveis.map(paraChaveMes));
    return Array.from(set).sort();
  }, [diasDisponiveis]);

  const diaSelecionado =
    diaAtivo && horariosPorDia[diaAtivo] ? diaAtivo : (diasDisponiveis[0] ?? null);

  const mesVisivel =
    mesAtivo && mesesDisponiveis.includes(mesAtivo)
      ? mesAtivo
      : diaSelecionado
        ? paraChaveMes(diaSelecionado)
        : (mesesDisponiveis[0] ?? null);

  const indiceMes = mesVisivel ? mesesDisponiveis.indexOf(mesVisivel) : -1;

  const irParaMes = (novoIndice: number) => {
    const proximoMes = mesesDisponiveis[novoIndice];
    if (!proximoMes) return;
    setMesAtivo(proximoMes);
    const primeiroDiaDoMes = diasDisponiveis.find((d) => d.startsWith(proximoMes));
    if (primeiroDiaDoMes) setDiaAtivo(primeiroDiaDoMes);
  };

  const contagemPorDia = useMemo(() => {
    const mapa: Record<string, number> = {};
    for (const h of horariosSelecionados) {
      const data = paraChaveDiaLocal(h);
      mapa[data] = (mapa[data] ?? 0) + 1;
    }
    return mapa;
  }, [horariosSelecionados]);

  const duracaoMs = duracaoMinutos * 60_000;

  const sobrepoeOutroSelecionado = (horario: string): boolean => {
    if (horariosSelecionados.includes(horario)) return false;
    const inicio = new Date(horario).getTime();
    const fim = inicio + duracaoMs;
    return horariosSelecionados.some((sel) => {
      const sInicio = new Date(sel).getTime();
      const sFim = sInicio + duracaoMs;
      return inicio < sFim && fim > sInicio;
    });
  };

  const alternarHorario = (horario: string) => {
    if (horariosSelecionados.includes(horario)) {
      onAlterarSelecao(horariosSelecionados.filter((h) => h !== horario));
      return;
    }
    // Em seleção única (ex.: reagendamento), clicar em outro horário substitui direto sem exigir desmarcar antes
    if (maximoSessoes === 1) {
      onAlterarSelecao([horario]);
      return;
    }
    if (horariosSelecionados.length >= maximoSessoes) return;
    if (sobrepoeOutroSelecionado(horario)) return;

    const novaLista = [...horariosSelecionados, horario].sort(
      (a, b) => new Date(a).getTime() - new Date(b).getTime()
    );
    onAlterarSelecao(novaLista);
  };

  if (carregando) {
    return (
      <div
        className="rounded-2xl border border-line bg-surface p-5 sm:p-6 space-y-5"
        aria-busy="true"
        aria-label="Carregando horários disponíveis"
      >
        <div className="space-y-2">
          <Skeleton className="h-6 w-56" />
          <Skeleton className="h-4 w-80 max-w-full" />
        </div>
        <div className="grid grid-cols-1 md:grid-cols-[290px_1fr] gap-6">
          <Skeleton className="h-72 w-full rounded-2xl" />
          <div className="space-y-3">
            <Skeleton className="h-5 w-48" />
            <div className="grid grid-cols-3 gap-2.5">
              {Array.from({ length: 9 }).map((_, i) => (
                <Skeleton key={i} className="h-11 rounded-xl" />
              ))}
            </div>
          </div>
        </div>
      </div>
    );
  }

  if (erroCarregamento) {
    return (
      <EmptyState
        icon={<AlertCircle className="h-6 w-6 text-danger-text" aria-hidden="true" />}
        title="Não foi possível carregar a agenda"
        description={erroCarregamento}
        action={
          <Button variant="secondary" onClick={recarregar}>
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            Tentar novamente
          </Button>
        }
      />
    );
  }

  if (horariosDisponiveis.length === 0) {
    return (
      <EmptyState
        icon={<CalendarDays className="h-6 w-6" aria-hidden="true" />}
        title="Agenda sem vagas no momento"
        description="Não há horários livres nos próximos 45 dias para esta duração. Tente selecionar outra duração ou verifique novamente em breve."
        action={
          <Button variant="secondary" size="sm" onClick={recarregar}>
            <RefreshCw className="h-3.5 w-3.5" aria-hidden="true" />
            Atualizar agenda
          </Button>
        }
      />
    );
  }

  const celulasMes = mesVisivel ? construirDiasDoMes(mesVisivel) : [];
  const horariosDoDia = diaSelecionado ? (horariosPorDia[diaSelecionado] ?? []) : [];
  const tituloDiaAtivo = diaSelecionado
    ? new Date(`${diaSelecionado}T12:00:00`).toLocaleDateString("pt-BR", {
        weekday: "long",
        day: "2-digit",
        month: "long",
      })
    : "";
  const limiteAtingido = maximoSessoes > 1 && horariosSelecionados.length >= maximoSessoes;

  return (
    <section
      aria-labelledby={ocultarCabecalho ? undefined : "seletor-horarios-titulo"}
      aria-label={ocultarCabecalho ? "Selecionar novo horário" : undefined}
      className={cn(
        "space-y-5",
        !ocultarCabecalho && "rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-[0_1px_2px_rgba(15,23,42,0.04)]"
      )}
    >
      {!ocultarCabecalho && (
        <div className="flex flex-col sm:flex-row sm:items-start sm:justify-between gap-3">
          <div>
            <h3 id="seletor-horarios-titulo" className="font-serif text-lg sm:text-xl font-semibold text-ink">
              Escolha datas e horários
            </h3>
            <p className="text-sm text-ink-muted mt-0.5">
              Selecione uma sessão avulsa ou combine até {maximoSessoes} horários nos próximos 45 dias.
            </p>
          </div>

          {descontoPacotePercentual > 0 &&
            (elegivelDescontoPacote ? (
              <Badge variant="sage" className="self-start py-1 px-3">
                <Sparkles className="h-3.5 w-3.5" aria-hidden="true" />
                Pacote {quantidadeMinimaPacote}+ sessões: {formatarPercentual(descontoPacotePercentual)}% OFF
              </Badge>
            ) : (
              <Badge variant="amber" className="self-start py-1 px-3">
                Desconto de pacote válido a partir de {duracaoMinimaDescontoPacote} min
              </Badge>
            ))}
        </div>
      )}

      <div className="grid grid-cols-1 md:grid-cols-[minmax(265px,305px)_1fr] gap-6 items-start">
        {/* Calendário mensal */}
        <div className="rounded-2xl border border-line bg-surface-subtle/55 p-4">
          <div className="flex items-center justify-between gap-2 mb-3">
            <h4 className="font-serif text-base font-semibold text-ink">
              {mesVisivel ? formatarTituloMes(mesVisivel) : ""}
            </h4>
            <div className="flex items-center gap-1">
              <button
                type="button"
                onClick={() => irParaMes(indiceMes - 1)}
                disabled={indiceMes <= 0}
                aria-label="Mês anterior"
                className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-line bg-surface text-ink-secondary hover:bg-surface-hover hover:text-ink disabled:opacity-40 disabled:cursor-not-allowed transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
              >
                <ChevronLeft className="h-4 w-4" aria-hidden="true" />
              </button>
              <button
                type="button"
                onClick={() => irParaMes(indiceMes + 1)}
                disabled={indiceMes < 0 || indiceMes >= mesesDisponiveis.length - 1}
                aria-label="Próximo mês"
                className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-line bg-surface text-ink-secondary hover:bg-surface-hover hover:text-ink disabled:opacity-40 disabled:cursor-not-allowed transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
              >
                <ChevronRight className="h-4 w-4" aria-hidden="true" />
              </button>
            </div>
          </div>

          <div className="grid grid-cols-7 gap-1 text-center mb-1.5" aria-hidden="true">
            {DIAS_SEMANA.map((d) => (
              <span key={d} className="text-[11px] font-semibold uppercase tracking-wide text-ink-muted py-1">
                {d}
              </span>
            ))}
          </div>

          <div className="grid grid-cols-7 gap-1" role="group" aria-label="Dias do mês">
            {celulasMes.map((celula, idx) => {
              if (!celula) {
                return <span key={`vazio-${idx}`} className="h-10" aria-hidden="true" />;
              }

              const slots = horariosPorDia[celula.chave];
              const disponivel = Boolean(slots && slots.length > 0);
              const ativo = diaSelecionado === celula.chave;
              const qtdSel = contagemPorDia[celula.chave] ?? 0;

              const rotuloAcessivel = new Date(`${celula.chave}T12:00:00`).toLocaleDateString("pt-BR", {
                weekday: "long",
                day: "numeric",
                month: "long",
              });

              return (
                <button
                  key={celula.chave}
                  type="button"
                  disabled={!disponivel}
                  aria-pressed={ativo}
                  aria-label={
                    disponivel
                      ? `${rotuloAcessivel} — ${slots.length} ${slots.length === 1 ? "horário disponível" : "horários disponíveis"}${qtdSel > 0 ? `, ${qtdSel} selecionado(s)` : ""}`
                      : `${rotuloAcessivel} — indisponível`
                  }
                  onClick={() => setDiaAtivo(celula.chave)}
                  className={cn(
                    "relative flex h-10 w-full flex-col items-center justify-center rounded-xl text-sm font-medium tabular-nums transition-all",
                    "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-offset-1 focus-visible:ring-offset-surface",
                    ativo
                      ? "bg-brand text-brand-fg font-semibold shadow-xs cursor-pointer"
                      : disponivel
                        ? "bg-surface text-ink border border-line hover:border-line-strong hover:bg-surface-hover cursor-pointer"
                        : "text-ink-muted/40 cursor-not-allowed"
                  )}
                >
                  <span>{celula.numero}</span>
                  {disponivel && !ativo && qtdSel === 0 && (
                    <span className="h-1 w-1 rounded-full bg-sage mt-0.5" aria-hidden="true" />
                  )}
                  {qtdSel > 0 && (
                    <span
                      aria-hidden="true"
                      className="absolute -top-1 -right-1 flex h-4.5 min-w-4.5 items-center justify-center rounded-full bg-sage px-1 text-[10px] font-bold text-sage-fg shadow-xs"
                    >
                      {qtdSel}
                    </span>
                  )}
                </button>
              );
            })}
          </div>

          <div className="mt-3.5 pt-3 border-t border-line flex flex-wrap items-center gap-x-4 gap-y-1.5 text-[11px] text-ink-muted">
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2 w-2 rounded-full bg-sage" aria-hidden="true" />
              Com horários
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2.5 w-2.5 rounded-sm bg-brand" aria-hidden="true" />
              Dia aberto
            </span>
          </div>
        </div>

        {/* Grade de horários do dia selecionado */}
        <div className="min-w-0">
          {diaSelecionado && (
            <>
              <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
                <p className="text-sm font-semibold text-ink capitalize flex items-center gap-2">
                  <Clock className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
                  {tituloDiaAtivo}
                </p>
                <span className="text-xs text-ink-muted tabular-nums">
                  {horariosDoDia.length} {horariosDoDia.length === 1 ? "horário livre" : "horários livres"}
                </span>
              </div>

              <div className="grid grid-cols-2 sm:grid-cols-3 gap-2.5">
                {horariosDoDia.map((horario) => {
                  const horaFormatada = new Date(horario).toLocaleTimeString("pt-BR", {
                    timeZone: "America/Sao_Paulo",
                    hour: "2-digit",
                    minute: "2-digit",
                  });
                  const selecionado = horariosSelecionados.includes(horario);
                  const conflita = sobrepoeOutroSelecionado(horario);
                  const desabilitado = !selecionado && (limiteAtingido || conflita);

                  return (
                    <button
                      key={horario}
                      type="button"
                      aria-pressed={selecionado}
                      disabled={desabilitado}
                      title={
                        conflita
                          ? "Conflita com outro horário já selecionado neste dia"
                          : limiteAtingido && !selecionado
                            ? `Limite de ${maximoSessoes} sessões por agendamento`
                            : undefined
                      }
                      onClick={() => alternarHorario(horario)}
                      className={cn(
                        "inline-flex h-11 items-center justify-center gap-1.5 rounded-xl border text-sm font-semibold tabular-nums transition-all",
                        "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-offset-2 focus-visible:ring-offset-surface",
                        selecionado
                          ? "bg-brand text-brand-fg border-brand shadow-xs cursor-pointer"
                          : desabilitado
                            ? "bg-surface-subtle/40 text-ink-muted/45 border-line/60 cursor-not-allowed line-through"
                            : "bg-surface-subtle/60 text-ink border-line hover:border-line-strong hover:bg-surface-hover cursor-pointer"
                      )}
                    >
                      {selecionado && <Check className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />}
                      <span>{horaFormatada}</span>
                    </button>
                  );
                })}
              </div>

              <p className="mt-3 text-xs text-ink-muted">
                Horários exibidos no fuso de Brasília (BRT). Duração selecionada:{" "}
                <strong className="font-semibold text-ink-secondary">{duracaoMinutos} minutos</strong>.
              </p>
            </>
          )}
        </div>
      </div>
    </section>
  );
}
