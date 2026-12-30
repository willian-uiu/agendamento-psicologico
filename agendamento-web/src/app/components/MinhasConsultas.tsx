"use client";

import { useCallback, useEffect, useState } from "react";
import { CalendarCheck2, CalendarSync, CalendarX2, Clock, RefreshCw, AlertCircle, Sparkles } from "lucide-react";
import { toast } from "sonner";
import { API_URL, formatarDataHora, formatarMoeda } from "@/lib/api";
import ModalReagendarConsulta from "@/app/components/ModalReagendarConsulta";
import { Badge, type BadgeVariant } from "@/components/ui/Badge";
import { Button } from "@/components/ui/Button";
import { EmptyState } from "@/components/ui/EmptyState";
import { Skeleton } from "@/components/ui/Skeleton";
import { Label, Textarea } from "@/components/ui/Input";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/Dialog";

type MinhaConsulta = {
  id: string;
  dataHora: string;
  dataFim: string;
  duracaoMinutos: number;
  valor: number;
  status: string;
  canceladaEm: string | null;
  motivoCancelamento: string | null;
  futura: boolean;
  podeCancelar: boolean;
  podeReagendar: boolean;
  quantidadeReagendamentos: number;
  dataHoraAnterior: string | null;
  cancelamentoBloqueadoPorReagendamento: boolean;
  pacoteId: string | null;
  descontoPercentual: number;
};

const rotuloStatus: Record<string, string> = {
  Confirmada: "Confirmada",
  Paga: "Paga",
  Pendente: "Aguardando pagamento",
  Cancelada: "Cancelada",
  AguardandoRemarcacao: "Aguardando remarcação",
};

const varianteStatus: Record<string, BadgeVariant> = {
  Confirmada: "sage",
  Paga: "sage",
  Pendente: "amber",
  AguardandoRemarcacao: "amber",
  Cancelada: "danger",
};

type Props = {
  idToken?: string;
  refreshKey: number;
  onConsultaCancelada: () => void;
  onIrParaAgendar?: () => void;
  onContagemProximas?: (total: number) => void;
};

export default function MinhasConsultas({
  idToken,
  refreshKey,
  onConsultaCancelada,
  onIrParaAgendar,
  onContagemProximas,
}: Props) {
  const [consultas, setConsultas] = useState<MinhaConsulta[]>([]);
  const [carregando, setCarregando] = useState(true);
  const [erro, setErro] = useState<string | null>(null);
  const [tentativa, setTentativa] = useState(0);
  const [consultaAlvo, setConsultaAlvo] = useState<MinhaConsulta | null>(null);
  const [consultaReagendar, setConsultaReagendar] = useState<MinhaConsulta | null>(null);
  const [motivo, setMotivo] = useState("");
  const [cancelando, setCancelando] = useState(false);

  const carregarHorariosReagendamento = useCallback(async () => {
    if (!idToken || !consultaReagendar) return [];
    const res = await fetch(`${API_URL}/api/Agendamentos/${consultaReagendar.id}/horarios-reagendamento`, {
      headers: { Authorization: `Bearer ${idToken}` },
    });
    if (!res.ok) {
      const corpo = await res.json().catch(() => null);
      throw new Error(corpo?.detail || corpo?.erro || "Não foi possível carregar os horários para reagendamento.");
    }
    return (await res.json()) as string[];
  }, [idToken, consultaReagendar]);

  const confirmarReagendamento = async (novaDataHora: string) => {
    if (!idToken || !consultaReagendar) return;
    const res = await fetch(`${API_URL}/api/Agendamentos/${consultaReagendar.id}/reagendar`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${idToken}`,
      },
      body: JSON.stringify({ novaDataHora }),
    });
    const corpo = await res.json().catch(() => null);
    if (!res.ok) {
      toast.error("Não foi possível reagendar", {
        description: corpo?.detail || corpo?.erro || "Tente escolher outro horário.",
      });
      throw new Error("Reagendamento falhou");
    }
    toast.success("Consulta reagendada!", {
      description: corpo?.mensagem ?? `Novo horário: ${formatarDataHora(novaDataHora)}`,
    });
    onConsultaCancelada();
  };

  const recarregar = useCallback(() => {
    setErro(null);
    setCarregando(true);
    setTentativa((t) => t + 1);
  }, []);

  useEffect(() => {
    if (!idToken) return;
    let ativo = true;

    fetch(`${API_URL}/api/Agendamentos/minhas`, {
      headers: { Authorization: `Bearer ${idToken}` },
    })
      .then((res) => {
        if (!res.ok) throw new Error("Falha ao buscar consultas");
        return res.json();
      })
      .then((dados) => {
        if (ativo && Array.isArray(dados)) {
          setConsultas(dados);
          setErro(null);
          const ativas = dados.filter(
            (c: MinhaConsulta) => c.futura && c.status !== "Cancelada"
          ).length;
          onContagemProximas?.(ativas);
        }
      })
      .catch((err) => {
        console.error("Erro ao carregar consultas do paciente:", err);
        if (ativo) setErro("Não foi possível carregar suas consultas agora.");
      })
      .finally(() => {
        if (ativo) setCarregando(false);
      });

    return () => {
      ativo = false;
    };
  }, [idToken, refreshKey, tentativa, onContagemProximas]);

  const confirmarCancelamento = async () => {
    if (!idToken || !consultaAlvo) return;
    setCancelando(true);
    try {
      const res = await fetch(`${API_URL}/api/Agendamentos/${consultaAlvo.id}/cancelar`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${idToken}`,
        },
        body: JSON.stringify({ motivo: motivo.trim() || null }),
      });

      const corpo = await res.json().catch(() => null);
      if (!res.ok) {
        toast.error("Não foi possível cancelar", {
          description: corpo?.detail || corpo?.erro || "Tente novamente ou fale com o consultório.",
        });
        return;
      }

      toast.success("Consulta cancelada", { description: corpo?.mensagem });
      setConsultaAlvo(null);
      setMotivo("");
      onConsultaCancelada();
    } catch {
      toast.error("Falha na conexão", { description: "Não foi possível comunicar com o servidor." });
    } finally {
      setCancelando(false);
    }
  };

  if (carregando) {
    return (
      <div className="space-y-3" aria-busy="true" aria-label="Carregando suas consultas">
        {[1, 2, 3].map((i) => (
          <Skeleton key={i} className="h-24 w-full rounded-2xl" />
        ))}
      </div>
    );
  }

  if (erro) {
    return (
      <EmptyState
        icon={<AlertCircle className="h-6 w-6 text-danger-text" aria-hidden="true" />}
        title="Erro ao carregar consultas"
        description={erro}
        action={
          <Button variant="secondary" onClick={recarregar}>
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            Tentar novamente
          </Button>
        }
      />
    );
  }

  if (consultas.length === 0) {
    return (
      <EmptyState
        icon={<CalendarCheck2 className="h-6 w-6" aria-hidden="true" />}
        title="Você ainda não tem consultas agendadas"
        description="Quando você agendar sua primeira sessão ou pacote, ela aparecerá aqui com status e opção de gerenciamento."
        action={
          onIrParaAgendar ? (
            <Button onClick={onIrParaAgendar}>Escolher horário</Button>
          ) : undefined
        }
      />
    );
  }

  const proximas = consultas.filter((c) => c.futura && c.status !== "Cancelada");
  const historico = consultas.filter((c) => !c.futura || c.status === "Cancelada");

  const renderLista = (itens: MinhaConsulta[]) => (
    <ul className="space-y-3">
      {itens.map((c) => {
        const bloqueadaPorPrazo =
          c.futura &&
          !c.podeCancelar &&
          (c.status === "Confirmada" || c.status === "Paga" || c.status === "AguardandoRemarcacao");

        return (
          <li
            key={c.id}
            className="rounded-2xl border border-line bg-surface p-4 sm:p-5 shadow-[0_1px_2px_rgba(15,23,42,0.03)] space-y-3"
          >
            <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
              <div className="space-y-1">
                <p className="font-semibold text-ink tabular-nums flex items-center gap-2">
                  <Clock className="h-4 w-4 text-ink-secondary shrink-0" aria-hidden="true" />
                  {formatarDataHora(c.dataHora)}
                </p>
                <div className="flex flex-wrap items-center gap-2 text-xs text-ink-muted tabular-nums">
                  <span>{c.duracaoMinutos} min</span>
                  <span aria-hidden="true">·</span>
                  <span className="font-medium text-ink-secondary">{formatarMoeda(c.valor)}</span>
                  {c.pacoteId && (
                    <Badge variant="sage" className="text-[11px]">
                      <Sparkles className="h-3 w-3" aria-hidden="true" />
                      {c.descontoPercentual > 0 ? `Pacote -${c.descontoPercentual}%` : "Pacote"}
                    </Badge>
                  )}
                  {c.quantidadeReagendamentos > 0 && (
                    <Badge variant="outline" className="text-[11px]">
                      <CalendarSync className="h-3 w-3" aria-hidden="true" />
                      Reagendada
                    </Badge>
                  )}
                </div>
              </div>

              <div className="flex flex-wrap items-center gap-2">
                <Badge variant={varianteStatus[c.status] ?? "default"}>
                  {rotuloStatus[c.status] ?? c.status}
                </Badge>

                {c.podeReagendar && (
                  <Button
                    variant="secondary"
                    size="sm"
                    onClick={() => setConsultaReagendar(c)}
                  >
                    <CalendarSync className="h-3.5 w-3.5" aria-hidden="true" />
                    Reagendar
                  </Button>
                )}

                {c.podeCancelar && (
                  <Button
                    variant="danger-outline"
                    size="sm"
                    onClick={() => {
                      setConsultaAlvo(c);
                      setMotivo("");
                    }}
                  >
                    <CalendarX2 className="h-3.5 w-3.5" aria-hidden="true" />
                    Cancelar
                  </Button>
                )}
              </div>
            </div>

            {c.motivoCancelamento && (
              <p className="text-xs text-ink-muted rounded-xl bg-surface-subtle px-3 py-2">
                <strong className="font-medium text-ink-secondary">Motivo registrado:</strong> {c.motivoCancelamento}
              </p>
            )}

            {bloqueadaPorPrazo && (
              <p className="text-xs text-amber-text rounded-xl bg-amber-soft border border-amber-border px-3 py-2">
                {c.cancelamentoBloqueadoPorReagendamento
                  ? "Esta sessão foi reagendada com menos de 12h do horário original e não pode ser cancelada online. Se precisar cancelar, fale diretamente com o consultório."
                  : c.podeReagendar
                    ? "Faltam menos de 12h para esta sessão (cancelamento online indisponível), mas você ainda pode reagendar até 2h antes."
                    : "Faltam menos de 2h para esta sessão. Para cancelar ou remarcar, fale diretamente com o consultório."}
              </p>
            )}
          </li>
        );
      })}
    </ul>
  );

  return (
    <div className="space-y-6">
      <div className="rounded-xl border border-line bg-surface-subtle/60 px-4 py-3 text-xs text-ink-muted leading-relaxed">
        Consultas confirmadas podem ser <strong className="font-semibold text-ink-secondary">reagendadas online (1× por sessão) com até 2 horas de antecedência</strong> e{" "}
        <strong className="font-semibold text-ink-secondary">canceladas com pelo menos 12 horas de antecedência</strong>.
      </div>

      {proximas.length > 0 && (
        <section aria-labelledby="proximas-consultas-titulo" className="space-y-3">
          <h3 id="proximas-consultas-titulo" className="font-serif text-lg font-semibold text-ink">
            Próximas sessões ({proximas.length})
          </h3>
          {renderLista(proximas)}
        </section>
      )}

      {historico.length > 0 && (
        <section aria-labelledby="historico-consultas-titulo" className="space-y-3">
          <h3 id="historico-consultas-titulo" className="font-serif text-lg font-semibold text-ink-secondary">
            Histórico ({historico.length})
          </h3>
          {renderLista(historico)}
        </section>
      )}

      <Dialog
        open={Boolean(consultaAlvo)}
        onOpenChange={(aberto) => {
          if (!aberto && !cancelando) {
            setConsultaAlvo(null);
            setMotivo("");
          }
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Cancelar consulta?</DialogTitle>
            <DialogDescription>
              {consultaAlvo?.status === "Pendente"
                ? consultaAlvo.pacoteId
                  ? "Ao cancelar esta reserva pendente, todas as sessões ainda não pagas deste pacote serão liberadas."
                  : "A reserva pendente será cancelada e o horário voltará a ficar livre na agenda."
                : "O horário será liberado e o consultório será notificado para combinar estorno ou reagendamento."}
            </DialogDescription>
          </DialogHeader>

          {consultaAlvo && (
            <div className="mt-4 space-y-4">
              <div className="rounded-xl bg-surface-subtle border border-line px-3.5 py-2.5 text-sm tabular-nums text-ink">
                <p className="font-semibold">{formatarDataHora(consultaAlvo.dataHora)}</p>
                <p className="text-xs text-ink-muted mt-0.5">
                  {consultaAlvo.duracaoMinutos} min · {formatarMoeda(consultaAlvo.valor)}
                </p>
              </div>

              <div>
                <Label htmlFor="motivo-cancelamento-paciente">Motivo do cancelamento (opcional)</Label>
                <Textarea
                  id="motivo-cancelamento-paciente"
                  maxLength={500}
                  rows={3}
                  value={motivo}
                  onChange={(e) => setMotivo(e.target.value)}
                  placeholder="Se desejar, informe o motivo ou preferência de remarcação..."
                />
              </div>
            </div>
          )}

          <DialogFooter>
            <Button
              variant="secondary"
              disabled={cancelando}
              onClick={() => setConsultaAlvo(null)}
            >
              Voltar
            </Button>
            <Button variant="danger" disabled={cancelando} onClick={confirmarCancelamento}>
              {cancelando ? "Cancelando..." : "Confirmar cancelamento"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {consultaReagendar && (
        <ModalReagendarConsulta
          aberto={Boolean(consultaReagendar)}
          onOpenChange={(o) => !o && setConsultaReagendar(null)}
          consultaId={consultaReagendar.id}
          dataHoraAtual={consultaReagendar.dataHora}
          duracaoMinutos={consultaReagendar.duracaoMinutos}
          avisoCancelamentoBloqueado={
            !consultaReagendar.podeCancelar &&
            !consultaReagendar.cancelamentoBloqueadoPorReagendamento
          }
          carregarHorarios={carregarHorariosReagendamento}
          onConfirmar={confirmarReagendamento}
        />
      )}
    </div>
  );
}
