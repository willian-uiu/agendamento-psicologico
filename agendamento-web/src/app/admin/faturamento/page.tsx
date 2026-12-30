import type { Metadata } from "next";
import { format } from "date-fns";
import { apiAdmin, exigirAdmin, FaturamentoResumo } from "@/lib/admin";
import { PainelFaturamento } from "@/app/admin/PainelFaturamento";

export const metadata: Metadata = {
  title: "Faturamento | Painel do Consultório",
};

export default async function FaturamentoPage() {
  await exigirAdmin();
  const inicial = await obterFaturamentoInicial();

  return (
    <div className="space-y-6">
      <header>
        <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted">Gestão financeira</p>
        <h1 className="font-serif text-3xl font-semibold tracking-tight text-ink mt-1">
          Faturamento e Receita Saúde
        </h1>
        <p className="text-sm text-ink-muted mt-1.5">
          Acompanhe entradas confirmadas por período e exporte lançamentos no formato do Carnê-Leão.
        </p>
      </header>

      <PainelFaturamento inicial={inicial} />
    </div>
  );
}

async function obterFaturamentoInicial(): Promise<FaturamentoResumo> {
  const hoje = format(new Date(), "yyyy-MM-dd");
  const vazio: FaturamentoResumo = {
    periodo: "mes",
    dataInicio: hoje,
    dataFim: hoje,
    granularidade: "dia",
    total: 0,
    quantidadeSessoesPagas: 0,
    ticketMedio: 0,
    serie: [],
    detalhes: [],
  };

  try {
    const res = await apiAdmin("/api/admin/faturamento?periodo=mes");
    return res.ok ? await res.json() : vazio;
  } catch {
    return vazio;
  }
}
