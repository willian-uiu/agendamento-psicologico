import Link from "next/link";
import { ArrowLeft, Compass } from "lucide-react";
import { BrandMark } from "@/components/ui/BrandMark";
import { buttonClasses } from "@/components/ui/Button";

export default function NotFound() {
  return (
    <main className="min-h-screen bg-canvas flex items-center justify-center p-6">
      <div className="w-full max-w-md rounded-3xl border border-line bg-surface p-8 sm:p-10 text-center shadow-xs space-y-5">
        <div className="flex justify-center">
          <BrandMark compacto titulo="Consultório" />
        </div>
        <div className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-surface-subtle border border-line text-ink-secondary">
          <Compass className="h-7 w-7" aria-hidden="true" />
        </div>
        <div className="space-y-1.5">
          <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted">Erro 404</p>
          <h1 className="font-serif text-2xl sm:text-3xl font-semibold text-ink">
            Página não encontrada
          </h1>
          <p className="text-sm text-ink-muted leading-relaxed">
            O endereço que você procurou não existe ou foi movido. Volte para a página inicial de agendamento.
          </p>
        </div>
        <div className="pt-2">
          <Link href="/" className={buttonClasses({ variant: "primary", size: "lg" })}>
            <ArrowLeft className="h-4 w-4" aria-hidden="true" />
            Voltar para o início
          </Link>
        </div>
      </div>
    </main>
  );
}
