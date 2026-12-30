"use client";

import { useState } from "react";
import { ArchiveRestore, Loader2, ShieldAlert, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { formatarDataHora } from "@/lib/api";
import { excluirPacienteAdmin, restaurarPacienteAdmin } from "../actions";
import { Alert } from "@/components/ui/Alert";
import { Button } from "@/components/ui/Button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/Dialog";

export function BannerPacienteExcluido({
  pacienteId,
  excluidoEm,
  excluidoPor,
}: {
  pacienteId: string;
  excluidoEm: string;
  excluidoPor: string | null;
}) {
  const [restaurando, setRestaurando] = useState(false);

  const restaurar = async () => {
    setRestaurando(true);
    try {
      const res = await restaurarPacienteAdmin(pacienteId);
      if (!res?.ok) {
        toast.error("Não foi possível restaurar", { description: res?.mensagem });
        return;
      }
      toast.success("Paciente restaurado", { description: res.mensagem });
    } finally {
      setRestaurando(false);
    }
  };

  return (
    <Alert variant="amber" title="Paciente excluído (modo somente leitura)">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
        <p className="leading-relaxed">
          Arquivado em <strong className="tabular-nums">{formatarDataHora(excluidoEm)}</strong>
          {excluidoPor ? ` por ${excluidoPor}` : ""}. O prontuário clínico (guarda legal de 5 anos pelo CFP) e os dados
          fiscais do Receita Saúde permanecem preservados. Edições e novas evoluções ficam bloqueadas até a restauração.
        </p>
        <Button
          variant="primary"
          size="sm"
          disabled={restaurando}
          onClick={restaurar}
          className="self-start sm:self-center shrink-0"
        >
          {restaurando ? (
            <>
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Restaurando...
            </>
          ) : (
            <>
              <ArchiveRestore className="h-4 w-4" aria-hidden="true" />
              Restaurar paciente
            </>
          )}
        </Button>
      </div>
    </Alert>
  );
}

export function ZonaRiscoExcluirPaciente({
  pacienteId,
  nomePaciente,
}: {
  pacienteId: string;
  nomePaciente: string;
}) {
  const [aberto, setAberto] = useState(false);
  const [excluindo, setExcluindo] = useState(false);
  const [erro, setErro] = useState<string | null>(null);

  const confirmarExclusao = async () => {
    setExcluindo(true);
    setErro(null);
    try {
      const res = await excluirPacienteAdmin(pacienteId);
      if (!res?.ok) {
        const msg = res?.mensagem ?? "Não foi possível excluir o paciente.";
        setErro(msg);
        toast.error("Exclusão bloqueada", { description: msg });
        return;
      }
      toast.success("Paciente excluído", { description: res.mensagem });
      setAberto(false);
    } finally {
      setExcluindo(false);
    }
  };

  return (
    <section
      aria-labelledby="zona-risco-titulo"
      className="rounded-2xl border border-danger-border bg-danger-soft/45 p-5 sm:p-6 space-y-4"
    >
      <div className="flex items-start gap-3">
        <ShieldAlert className="h-5 w-5 text-danger-text shrink-0 mt-0.5" aria-hidden="true" />
        <div className="space-y-1">
          <h3 id="zona-risco-titulo" className="font-serif text-lg font-semibold text-danger-text">
            Zona de risco — Excluir paciente
          </h3>
          <p className="text-xs sm:text-sm text-ink-secondary leading-relaxed">
            <strong>Desativar</strong> apenas impede novos agendamentos mantendo o paciente na lista principal.{" "}
            <strong>Excluir (soft delete)</strong> arquiva o cadastro da operação diária, cancela reservas pendentes e
            mantém prontuário (CFP 5 anos) e dados fiscais (Receita Saúde) protegidos para consulta somente leitura ou
            restauração futura.
          </p>
        </div>
      </div>

      <div>
        <Button
          variant="danger-outline"
          size="sm"
          onClick={() => {
            setErro(null);
            setAberto(true);
          }}
        >
          <Trash2 className="h-4 w-4" aria-hidden="true" />
          Excluir paciente
        </Button>
      </div>

      <Dialog open={aberto} onOpenChange={(o) => !excluindo && setAberto(o)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Excluir {nomePaciente}?</DialogTitle>
            <DialogDescription>
              O paciente deixará de aparecer nas listas ativas e não poderá fazer novos agendamentos com esta conta
              Google. Reservas pendentes serão canceladas automaticamente; consultas pagas futuras impedem a exclusão
              até serem tratadas.
            </DialogDescription>
          </DialogHeader>

          {erro && (
            <div className="mt-4">
              <Alert variant="danger">{erro}</Alert>
            </div>
          )}

          <DialogFooter>
            <Button variant="secondary" disabled={excluindo} onClick={() => setAberto(false)}>
              Cancelar
            </Button>
            <Button variant="danger" disabled={excluindo} onClick={confirmarExclusao}>
              {excluindo ? (
                <>
                  <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                  Excluindo...
                </>
              ) : (
                "Sim, excluir paciente"
              )}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </section>
  );
}
