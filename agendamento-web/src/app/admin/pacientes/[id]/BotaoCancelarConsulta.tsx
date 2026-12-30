"use client";

import { useActionState, useEffect, useState } from "react";
import { CalendarX2 } from "lucide-react";
import { toast } from "sonner";
import { cancelarConsultaAdmin, type EstadoForm } from "../actions";
import { Button } from "@/components/ui/Button";
import { Label, Textarea } from "@/components/ui/Input";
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
  pacienteId: string;
  consultaId: string;
  estavaPaga: boolean;
  resumoData?: string;
};

export default function BotaoCancelarConsulta({ pacienteId, consultaId, estavaPaga, resumoData }: Props) {
  const [aberto, setAberto] = useState(false);
  const [estado, acao, enviando] = useActionState<EstadoForm, FormData>(
    cancelarConsultaAdmin.bind(null, pacienteId, consultaId),
    null
  );

  useEffect(() => {
    if (!estado) return;
    if (estado.ok) {
      toast.success("Consulta cancelada", { description: estado.mensagem });
    } else {
      toast.error("Não foi possível cancelar", { description: estado.mensagem });
    }
  }, [estado]);

  if (estado?.ok) {
    return <span className="text-xs font-medium text-sage-text">Cancelada</span>;
  }

  const inputId = `motivo-cancelar-${consultaId}`;

  return (
    <>
      <Button variant="danger-outline" size="sm" onClick={() => setAberto(true)}>
        <CalendarX2 className="h-3.5 w-3.5" aria-hidden="true" />
        Cancelar
      </Button>

      <Dialog open={aberto} onOpenChange={(o) => !enviando && setAberto(o)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Cancelar consulta?</DialogTitle>
            <DialogDescription>
              {estavaPaga
                ? "Esta ação remove o evento do Google Agenda, notifica o paciente por e-mail e abre uma pendência para tratar o estorno."
                : "Esta ação cancela a reserva pendente e libera imediatamente o horário na agenda."}
            </DialogDescription>
          </DialogHeader>

          <form action={acao} className="mt-4 space-y-4">
            {resumoData && (
              <div className="rounded-xl border border-line bg-surface-subtle px-3.5 py-2.5 text-sm font-medium text-ink tabular-nums">
                Sessão: {resumoData}
              </div>
            )}

            <div>
              <Label htmlFor={inputId}>Motivo do cancelamento (opcional)</Label>
              <Textarea
                id={inputId}
                name="motivo"
                rows={3}
                maxLength={500}
                placeholder="Informe um motivo para registro e comunicação com o paciente..."
              />
            </div>

            {estado && !estado.ok && <Alert variant="danger">{estado.mensagem}</Alert>}

            <DialogFooter>
              <Button variant="secondary" disabled={enviando} onClick={() => setAberto(false)}>
                Voltar
              </Button>
              <Button type="submit" variant="danger" disabled={enviando}>
                {enviando ? "Cancelando..." : "Confirmar cancelamento"}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
