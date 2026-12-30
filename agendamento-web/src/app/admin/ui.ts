// Classes compartilhadas do painel admin alinhadas aos tokens semânticos WCAG 2.2 AA em globals.css
export const ui = {
  card: "bg-surface border border-line rounded-2xl shadow-[0_1px_2px_rgba(15,23,42,0.04)]",
  titulo: "text-ink",
  textoSecundario: "text-ink-muted",
  foco: "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-offset-2 focus-visible:ring-offset-surface",
  botaoPrimario:
    "inline-flex items-center justify-center gap-2 px-4 py-2.5 rounded-xl text-sm font-medium bg-brand text-brand-fg hover:bg-brand-hover transition-colors cursor-pointer disabled:opacity-55 disabled:cursor-not-allowed",
  botaoSecundario:
    "inline-flex items-center justify-center gap-2 px-4 py-2.5 rounded-xl text-sm font-medium border border-line-strong/70 bg-surface text-ink hover:bg-surface-subtle transition-colors cursor-pointer disabled:opacity-55 disabled:cursor-not-allowed",
  input:
    "w-full rounded-xl border border-line-strong/70 bg-surface px-3.5 py-2.5 text-sm text-ink placeholder:text-ink-muted/80 transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-offset-2 focus-visible:ring-offset-surface",
  label: "block text-sm font-medium text-ink mb-1.5",
  link: "font-medium text-ink-secondary underline-offset-4 hover:underline hover:text-ink",
  badgeSocial: "inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-semibold bg-brand-soft text-ink border border-line",
  badgePadrao: "inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-semibold border border-line-strong/70 text-ink-secondary",
  badgeAtivo: "inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-semibold bg-sage-soft text-sage-text border border-sage-border",
  badgeInativo: "inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-semibold bg-danger-soft text-danger-text border border-danger-border",
};

export const rotuloTipo = (tipo: string) => (tipo === "Social" ? "Social" : "Padrão");

export const rotuloStatusConsulta: Record<string, string> = {
  Pendente: "Aguardando pagamento",
  Paga: "Paga",
  Confirmada: "Confirmada",
  Cancelada: "Cancelada",
  AguardandoRemarcacao: "Aguardando remarcação",
};

const rotulosForma: Record<string, string> = {
  Pix: "Pix",
  CartaoCredito: "Cartão de crédito",
  PixManual: "Pix (manual)",
  CartaoManual: "Cartão (manual)",
  DinheiroTransferencia: "Dinheiro / Transferência",
  OutroManual: "Outro (manual)",
};

export const rotuloFormaPagamento = (forma: string | null | undefined, parcelas?: number | null): string | null => {
  if (!forma || forma === "NaoInformada") return null;
  const base = rotulosForma[forma] ?? forma;
  if (forma === "CartaoCredito" && parcelas && parcelas > 0) {
    return `${base} (${parcelas}×)`;
  }
  return base;
};
