"use server";

import { revalidatePath } from "next/cache";
import { apiAdmin, exigirAdmin, type JanelaDto } from "@/lib/admin";

export type EstadoForm = { ok: boolean; mensagem: string } | null;

export type ConsultaFora = { consultaId: string; pacienteId: string; nomePaciente: string; dataHora: string; dataFim: string; status: string };
export type EstadoExpediente = (EstadoForm & { consultasFora?: ConsultaFora[] }) | null;

async function lerErro(res: Response, padrao: string) {
  try {
    const corpo = await res.json();
    return corpo.detail || corpo.erro || padrao;
  } catch {
    return padrao;
  }
}

// Aceita "1.234,56" / "150,00" (padrão brasileiro), "150.00" e "10%"
function lerValor(bruto: FormDataEntryValue | null) {
  const texto = String(bruto ?? "").replace(/[R$%\s]/g, "");
  return Number(texto.includes(",") ? texto.replace(/\./g, "").replace(",", ".") : texto);
}

async function enviar(path: string, corpo: unknown) {
  return apiAdmin(path, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(corpo),
  });
}

export async function salvarPerfil(_estado: EstadoForm, formData: FormData): Promise<EstadoForm> {
  await exigirAdmin();
  const res = await enviar("/api/admin/configuracoes/perfil", {
    nomeExibicao: formData.get("nomeExibicao"),
    crp: formData.get("crp"),
    abordagem: formData.get("abordagem"),
    bio: formData.get("bio"),
    modalidade: formData.get("modalidade"),
  });
  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível salvar o perfil.") };

  revalidatePath("/admin/configuracoes");
  revalidatePath("/");
  return { ok: true, mensagem: "Perfil salvo. Os pacientes já veem as alterações." };
}

export async function salvarSessoes(_estado: EstadoForm, formData: FormData): Promise<EstadoForm> {
  await exigirAdmin();
  const duracoesPermitidas = formData.getAll("duracoesPermitidas").map(Number);
  const duracaoPadraoMinutos = Number(formData.get("duracaoPadraoMinutos"));
  const quantidadeMinimaPacote = Number(formData.get("quantidadeMinimaPacote"));
  const descontoPacotePercentual = lerValor(formData.get("descontoPacotePercentual") ?? "0");

  if (duracoesPermitidas.length === 0)
    return { ok: false, mensagem: "Marque pelo menos uma duração de sessão." };
  if (!Number.isInteger(quantidadeMinimaPacote) || !Number.isFinite(descontoPacotePercentual))
    return { ok: false, mensagem: "Informe valores válidos para o desconto por pacote." };

  const precosDuracao: { duracaoMinutos: number; valorPadrao: number; valorSocial: number }[] = [];
  for (const duracao of duracoesPermitidas) {
    const valorPadrao = lerValor(formData.get(`precoPadrao_${duracao}`));
    const valorSocial = lerValor(formData.get(`precoSocial_${duracao}`));
    if (!Number.isFinite(valorPadrao) || !Number.isFinite(valorSocial)) {
      return { ok: false, mensagem: `Informe valores válidos para a sessão de ${duracao} min, por exemplo 150,00.` };
    }
    precosDuracao.push({ duracaoMinutos: duracao, valorPadrao, valorSocial });
  }

  const precoPadrao = precosDuracao.find((p) => p.duracaoMinutos === duracaoPadraoMinutos) ?? precosDuracao[0];

  const res = await enviar("/api/admin/configuracoes/sessoes", {
    valorSessaoPadrao: precoPadrao.valorPadrao,
    valorSessaoSocialPadrao: precoPadrao.valorSocial,
    duracoesPermitidas,
    duracaoPadraoMinutos,
    quantidadeMinimaPacote,
    descontoPacotePercentual,
    precosDuracao,
  });
  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível salvar as sessões.") };

  revalidatePath("/admin/configuracoes");
  revalidatePath("/admin/pacientes", "layout");
  revalidatePath("/");
  return { ok: true, mensagem: "Sessões, valores por duração e desconto de pacote salvos com sucesso." };
}

export async function salvarExpediente(_estado: EstadoExpediente, formData: FormData): Promise<EstadoExpediente> {
  await exigirAdmin();
  let janelas: JanelaDto[];
  try {
    janelas = JSON.parse(String(formData.get("janelas") ?? "[]"));
  } catch {
    return { ok: false, mensagem: "Dados do expediente inválidos." };
  }

  const res = await enviar("/api/admin/configuracoes/expediente", { janelas });
  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível salvar o horário de atendimento.") };

  const { consultasForaDoHorario } = (await res.json()) as { consultasForaDoHorario: ConsultaFora[] };
  revalidatePath("/admin/configuracoes");
  return {
    ok: true,
    mensagem: "Horário de atendimento salvo. A agenda dos pacientes já reflete as mudanças.",
    consultasFora: consultasForaDoHorario,
  };
}
