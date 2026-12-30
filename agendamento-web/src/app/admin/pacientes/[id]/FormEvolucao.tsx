"use client";

import { useActionState, useEffect, useRef } from "react";
import { Loader2, Lock, Plus } from "lucide-react";
import { toast } from "sonner";
import { registrarEvolucao, type EstadoForm } from "../actions";
import { Button } from "@/components/ui/Button";
import { Label, Textarea } from "@/components/ui/Input";

export default function FormEvolucao({ pacienteId }: { pacienteId: string }) {
  const [estado, acao, salvando] = useActionState<EstadoForm, FormData>(
    registrarEvolucao.bind(null, pacienteId),
    null
  );
  const formRef = useRef<HTMLFormElement>(null);

  useEffect(() => {
    if (!estado) return;
    if (estado.ok) {
      formRef.current?.reset();
      toast.success("Evolução registrada", { description: estado.mensagem });
    } else {
      toast.error("Não foi possível registrar", { description: estado.mensagem });
    }
  }, [estado]);

  return (
    <form ref={formRef} action={acao} className="space-y-3.5">
      <div>
        <Label htmlFor="notas">Nova evolução clínica</Label>
        <Textarea
          id="notas"
          name="notas"
          rows={5}
          required
          aria-describedby="notas-ajuda"
          placeholder="Registre observações, intervenções e encaminhamentos da sessão..."
        />
        <p id="notas-ajuda" className="mt-1.5 flex items-center gap-1.5 text-xs text-ink-muted">
          <Lock className="h-3.5 w-3.5 text-sage-text shrink-0" aria-hidden="true" />
          Armazenado com criptografia e visível exclusivamente no painel do consultório.
        </p>
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" disabled={salvando}>
          {salvando ? (
            <>
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Registrando...
            </>
          ) : (
            <>
              <Plus className="h-4 w-4" aria-hidden="true" />
              Registrar evolução
            </>
          )}
        </Button>
        <p aria-live="polite" className={`text-sm font-medium ${estado?.ok ? "text-sage-text" : "text-danger-text"}`}>
          {estado?.mensagem}
        </p>
      </div>
    </form>
  );
}
