"use server";

import { apiAdmin, exigirAdmin, FaturamentoResumo, PeriodoFaturamento } from "@/lib/admin";

const PERIODOS_VALIDOS = new Set<PeriodoFaturamento>(["hoje", "semana", "mes", "ano", "personalizado"]);
const DATA_ISO_REGEX = /^\d{4}-\d{2}-\d{2}$/;

export type ResultadoFaturamentoAction =
  | { ok: true; dados: FaturamentoResumo }
  | { ok: false; erro: string };

export async function consultarFaturamento(
  periodo: PeriodoFaturamento,
  inicio?: string,
  fim?: string
): Promise<ResultadoFaturamentoAction> {
  await exigirAdmin();

  if (!PERIODOS_VALIDOS.has(periodo)) {
    return { ok: false, erro: "Período inválido." };
  }

  const params = new URLSearchParams({ periodo });

  if (periodo === "personalizado") {
    const inicioLimpo = inicio?.trim() ?? "";
    const fimLimpo = fim?.trim() ?? "";

    if (!DATA_ISO_REGEX.test(inicioLimpo) || !DATA_ISO_REGEX.test(fimLimpo)) {
      return { ok: false, erro: "Informe a data inicial e a data final válidas." };
    }
    if (inicioLimpo > fimLimpo) {
      return { ok: false, erro: "A data inicial não pode ser maior que a data final." };
    }

    params.set("inicio", inicioLimpo);
    params.set("fim", fimLimpo);
  }

  try {
    const res = await apiAdmin(`/api/admin/faturamento?${params.toString()}`);
    if (!res.ok) {
      let mensagem = "Não foi possível carregar o faturamento.";
      try {
        const body = await res.json();
        if (typeof body?.erro === "string" && body.erro.trim()) {
          mensagem = body.erro;
        }
      } catch {
        // resposta não JSON
      }
      return { ok: false, erro: mensagem };
    }

    const dados = (await res.json()) as FaturamentoResumo;
    return { ok: true, dados };
  } catch {
    return { ok: false, erro: "Falha de conexão ao consultar o faturamento." };
  }
}
