"use client";

import { useEffect } from "react";
import Link from "next/link";
import { AlertTriangle, RefreshCw } from "lucide-react";
import { Button, buttonClasses } from "@/components/ui/Button";

export default function GlobalError({
  error,
  reset,
}: {
  error: Error & { digest?: string };
  reset: () => void;
}) {
  useEffect(() => {
    console.error("Erro na aplicação:", error);
  }, [error]);

  return (
    <main className="min-h-screen bg-canvas flex items-center justify-center p-6">
      <div
        role="alert"
        className="w-full max-w-md rounded-3xl border border-line bg-surface p-8 sm:p-10 text-center shadow-xs space-y-5"
      >
        <div className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-danger-soft border border-danger-border text-danger-text">
          <AlertTriangle className="h-7 w-7" aria-hidden="true" />
        </div>
        <div className="space-y-1.5">
          <h1 className="font-serif text-2xl font-semibold text-ink">Algo não saiu como esperado</h1>
          <p className="text-sm text-ink-muted leading-relaxed">
            Ocorreu uma falha temporária ao carregar esta página. Você pode tentar novamente agora.
          </p>
        </div>
        <div className="flex flex-wrap justify-center gap-3 pt-1">
          <Button onClick={reset}>
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
            Tentar novamente
          </Button>
          <Link href="/" className={buttonClasses({ variant: "secondary" })}>
            Ir para o início
          </Link>
        </div>
      </div>
    </main>
  );
}
