"use client";

import { useEffect } from "react";
import Link from "next/link";
import { AlertTriangle, RefreshCw } from "lucide-react";
import { Button, buttonClasses } from "@/components/ui/Button";

export default function AdminError({
  error,
  reset,
}: {
  error: Error & { digest?: string };
  reset: () => void;
}) {
  useEffect(() => {
    console.error("Erro no painel administrativo:", error);
  }, [error]);

  return (
    <div
      role="alert"
      className="mx-auto max-w-lg rounded-3xl border border-line bg-surface p-8 text-center shadow-xs space-y-5 my-8"
    >
      <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-danger-soft border border-danger-border text-danger-text">
        <AlertTriangle className="h-6 w-6" aria-hidden="true" />
      </div>
      <div className="space-y-1.5">
        <h1 className="font-serif text-2xl font-semibold text-ink">Erro ao carregar esta seção</h1>
        <p className="text-sm text-ink-muted leading-relaxed">
          Não foi possível comunicar com a API do consultório agora. Tente recarregar a seção.
        </p>
      </div>
      <div className="flex flex-wrap justify-center gap-3">
        <Button onClick={reset}>
          <RefreshCw className="h-4 w-4" aria-hidden="true" />
          Recarregar
        </Button>
        <Link href="/admin" className={buttonClasses({ variant: "secondary" })}>
          Voltar à Visão Geral
        </Link>
      </div>
    </div>
  );
}
