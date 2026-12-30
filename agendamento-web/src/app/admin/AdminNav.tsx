"use client";

import { useState } from "react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { signOut } from "next-auth/react";
import {
  BarChart3,
  BellRing,
  ExternalLink,
  LayoutDashboard,
  LogOut,
  Menu,
  Settings,
  Users,
} from "lucide-react";
import ThemeToggle from "@/app/components/ThemeToggle";
import { BrandMark } from "@/components/ui/BrandMark";
import { Button } from "@/components/ui/Button";
import { Dialog, DialogTitle, SheetContent } from "@/components/ui/Dialog";
import { cn } from "@/lib/cn";

const itens = [
  {
    href: "/admin",
    rotulo: "Visão Geral",
    icone: LayoutDashboard,
    ativo: (p: string) => p === "/admin",
  },
  {
    href: "/admin/faturamento",
    rotulo: "Faturamento",
    icone: BarChart3,
    ativo: (p: string) => p.startsWith("/admin/faturamento"),
  },
  {
    href: "/admin/pacientes",
    rotulo: "Pacientes",
    icone: Users,
    ativo: (p: string) => p.startsWith("/admin/pacientes"),
  },
  {
    href: "/admin/pendencias",
    rotulo: "Pendências",
    icone: BellRing,
    ativo: (p: string) => p.startsWith("/admin/pendencias"),
  },
  {
    href: "/admin/configuracoes",
    rotulo: "Configurações",
    icone: Settings,
    ativo: (p: string) => p.startsWith("/admin/configuracoes"),
  },
];

type Props = {
  pendenciasAbertas?: number;
  emailAdmin?: string | null;
};

function ConteudoSidebar({
  pendenciasAbertas = 0,
  emailAdmin,
  onNavegar,
}: Props & { onNavegar?: () => void }) {
  const pathname = usePathname();

  return (
    <div className="flex h-full flex-col">
      <div className="px-5 py-5 border-b border-line">
        <Link
          href="/admin"
          onClick={onNavegar}
          className="block rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
        >
          <BrandMark compacto titulo="Consultório" subtitulo="Painel administrativo" />
        </Link>
      </div>

      <nav aria-label="Navegação do painel" className="flex-1 overflow-y-auto px-3 py-4">
        <ul className="space-y-1">
          {itens.map((item) => {
            const ativo = item.ativo(pathname);
            const Icon = item.icone;
            return (
              <li key={item.href}>
                <Link
                  href={item.href}
                  onClick={onNavegar}
                  aria-current={ativo ? "page" : undefined}
                  className={cn(
                    "flex items-center justify-between gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium transition-colors",
                    "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-offset-2 focus-visible:ring-offset-surface",
                    ativo
                      ? "bg-brand text-brand-fg shadow-xs"
                      : "text-ink-secondary hover:bg-surface-subtle hover:text-ink"
                  )}
                >
                  <span className="flex items-center gap-3 min-w-0">
                    <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
                    <span className="truncate">{item.rotulo}</span>
                  </span>
                  {item.href === "/admin/pendencias" && pendenciasAbertas > 0 && (
                    <span
                      className={cn(
                        "inline-flex h-5 min-w-5 items-center justify-center rounded-full px-1.5 text-[11px] font-bold tabular-nums",
                        ativo ? "bg-surface text-ink" : "bg-danger text-danger-fg"
                      )}
                    >
                      {pendenciasAbertas}
                      <span className="sr-only">
                        {" "}
                        {pendenciasAbertas === 1 ? "pendência aberta" : "pendências abertas"}
                      </span>
                    </span>
                  )}
                </Link>
              </li>
            );
          })}
        </ul>
      </nav>

      <div className="border-t border-line p-3 space-y-2">
        <Link
          href="/"
          onClick={onNavegar}
          className="flex items-center gap-2.5 rounded-xl px-3.5 py-2 text-sm font-medium text-ink-secondary hover:bg-surface-subtle hover:text-ink transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
        >
          <ExternalLink className="h-4 w-4 shrink-0" aria-hidden="true" />
          <span>Ver página pública</span>
        </Link>

        <div className="rounded-xl border border-line bg-surface-subtle/60 p-3 space-y-2.5">
          <div className="flex items-center justify-between gap-2">
            <div className="min-w-0">
              <p className="text-[11px] font-medium uppercase tracking-wide text-ink-muted">Conta</p>
              <p className="text-xs font-medium text-ink truncate" title={emailAdmin ?? undefined}>
                {emailAdmin ?? "Administrador"}
              </p>
            </div>
            <ThemeToggle className="h-8 w-8 shrink-0" />
          </div>
          <Button
            variant="ghost"
            size="sm"
            className="w-full justify-start text-danger-text hover:bg-danger-soft hover:text-danger-text"
            onClick={() => signOut({ callbackUrl: "/" })}
          >
            <LogOut className="h-3.5 w-3.5" aria-hidden="true" />
            Sair do painel
          </Button>
        </div>
      </div>
    </div>
  );
}

export default function AdminNav({ pendenciasAbertas = 0, emailAdmin }: Props) {
  const [menuAberto, setMenuAberto] = useState(false);

  return (
    <>
      {/* Sidebar fixa no desktop */}
      <aside className="hidden lg:flex lg:w-64 lg:shrink-0 lg:flex-col lg:sticky lg:top-0 lg:h-screen border-r border-line bg-surface">
        <ConteudoSidebar pendenciasAbertas={pendenciasAbertas} emailAdmin={emailAdmin} />
      </aside>

      {/* Topbar + Drawer no mobile */}
      <header className="sticky top-0 z-30 flex items-center justify-between gap-3 border-b border-line bg-surface/95 backdrop-blur-md px-4 py-3 lg:hidden">
        <div className="flex items-center gap-2.5 min-w-0">
          <button
            type="button"
            onClick={() => setMenuAberto(true)}
            aria-label="Abrir menu do painel"
            className="relative inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-xl border border-line bg-surface-subtle text-ink hover:bg-surface-hover transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            <Menu className="h-4 w-4" aria-hidden="true" />
            {pendenciasAbertas > 0 && (
              <span
                aria-hidden="true"
                className="absolute -top-1 -right-1 h-2.5 w-2.5 rounded-full bg-danger ring-2 ring-surface"
              />
            )}
          </button>
          <Link href="/admin" className="min-w-0">
            <BrandMark compacto titulo="Consultório" />
          </Link>
        </div>

        <ThemeToggle />

        <Dialog open={menuAberto} onOpenChange={setMenuAberto}>
          <SheetContent side="left" aria-describedby={undefined}>
            <DialogTitle className="sr-only">Menu do painel administrativo</DialogTitle>
            <ConteudoSidebar
              pendenciasAbertas={pendenciasAbertas}
              emailAdmin={emailAdmin}
              onNavegar={() => setMenuAberto(false)}
            />
          </SheetContent>
        </Dialog>
      </header>
    </>
  );
}
