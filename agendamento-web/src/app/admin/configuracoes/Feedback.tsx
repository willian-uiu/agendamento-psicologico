"use client";

import { useEffect } from "react";
import { toast } from "sonner";

// Mensagem inline anunciada a leitores de tela + toast unificado com o restante da aplicação
export default function Feedback({ estado }: { estado: { ok: boolean; mensagem: string } | null }) {
  useEffect(() => {
    if (!estado?.mensagem) return;
    if (estado.ok) toast.success(estado.mensagem);
    else toast.error(estado.mensagem);
  }, [estado]);

  if (!estado?.mensagem) return null;

  return (
    <p
      aria-live="polite"
      className={`text-sm font-medium ${estado.ok ? "text-sage-text" : "text-danger-text"}`}
    >
      {estado.mensagem}
    </p>
  );
}
