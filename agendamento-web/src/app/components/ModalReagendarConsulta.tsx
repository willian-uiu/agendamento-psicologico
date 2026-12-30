"use client";

import { useState } from "react";
import { ArrowRight, CalendarSync, Loader2 } from "lucide-react";
import SeletorHorarios from "@/app/components/SeletorHorarios";
import { formatarDataHora } from "@/lib/api";
import { Button } from "@/components/ui/Button";
import { Alert } from "@/components/ui/Alert";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/Dialog";

type Props = {
  aberto: boolean;
  onOpenChange: (aberto: boolean) => void;
  consultaId: string;
  dataHoraAtual: string;
  duracaoMinutos: number;
  avisoCancelamentoBloqueado?: boolean;
  carregarHorarios: () => Promise<string[]>;
  onConfirmar: (novaDataHora: string) => Promise<void>;
};

export default function ModalReagendarConsulta({
  aberto,
  onOpenChange,
  consultaId,
  dataHoraAtual,
  duracaoMinutos,
  avisoCancelamentoBloqueado = false,
  carregarHorarios,
  onConfirmar,
}: Props) {
  const [selecionado, setSelecionado] = useState<string[]>([]);
  const [enviando, setEnviando] = useState(false);

  const novoHorario = selecionado[0] ?? null;

  const handleOpenChange = (novoAberto: boolean) => {
    if (enviando) return;
    if (!novoAberto) setSelecionado([]);
    onOpenChange(novoAberto);
  };

  const confirmar = async () => {
    if (!novoHorario) return;
    setEnviando(true);
    try {
      await onConfirmar(novoHorario);
      setSelecionado([]);
      onOpenChange(false);
    } finally {
      setEnviando(false);
    }
  };

  return (
    <Dialog open={aberto} onOpenChange={handleOpenChange}>
      <DialogContent className="max-w-3xl max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <CalendarSync className="h-5 w-5 text-ink-secondary shrink-0" aria-hidden="true" />
            Reagendar consulta
          </DialogTitle>
          <DialogDescription>
            Escolha o novo dia e horário na agenda abaixo. A duração ({duracaoMinutos} min) e o valor da sessão permanecem os mesmos.
          </DialogDescription>
        </DialogHeader>

        <div className="mt-4 space-y-4">
          {/* Comparativo Horário atual -> Novo horário */}
          <div className="grid grid-cols-1 sm:grid-cols-[1fr_auto_1fr] items-center gap-2.5 rounded-2xl border border-line bg-surface-subtle/60 p-3.5 text-sm">
            <div>
              <p className="text-[11px] font-semibold uppercase tracking-wide text-ink-muted">Horário atual</p>
              <p className="font-semibold text-ink tabular-nums mt-0.5">{formatarDataHora(dataHoraAtual)}</p>
            </div>
            <ArrowRight className="h-4 w-4 text-ink-muted hidden sm:block" aria-hidden="true" />
            <div>
              <p className="text-[11px] font-semibold uppercase tracking-wide text-ink-muted">Novo horário</p>
              <p
                className={
                  novoHorario
                    ? "font-semibold text-sage-text tabular-nums mt-0.5"
                    : "text-xs text-ink-muted mt-0.5"
                }
              >
                {novoHorario ? formatarDataHora(novoHorario) : "Selecione um horário abaixo"}
              </p>
            </div>
          </div>

          {avisoCancelamentoBloqueado && (
            <Alert variant="amber">
              Como faltam menos de <strong>12 horas</strong> para o horário original, após reagendar não será possível
              cancelar esta sessão online — caso precise cancelar depois, fale diretamente com o consultório.
            </Alert>
          )}

          {aberto && (
            <SeletorHorarios
              key={consultaId}
              psicologoId={consultaId}
              carregarHorarios={carregarHorarios}
              ocultarCabecalho
              horariosSelecionados={selecionado}
              onAlterarSelecao={setSelecionado}
              duracaoMinutos={duracaoMinutos}
              maximoSessoes={1}
              descontoPacotePercentual={0}
            />
          )}
        </div>

        <DialogFooter>
          <Button variant="secondary" disabled={enviando} onClick={() => handleOpenChange(false)}>
            Voltar
          </Button>
          <Button variant="sage" disabled={!novoHorario || enviando} onClick={confirmar}>
            {enviando ? (
              <>
                <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                Reagendando...
              </>
            ) : (
              "Confirmar reagendamento"
            )}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
