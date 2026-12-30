"use server";

import { revalidatePath } from "next/cache";
import { apiAdmin, ehUuidValido, exigirAdmin } from "@/lib/admin";

export type EstadoForm = { ok: boolean; mensagem: string } | null;

async function lerErro(res: Response, padrao: string) {
  try {
    const corpo = await res.json();
    return corpo.detail || corpo.erro || padrao;
  } catch {
    return padrao;
  }
}

async function postar(path: string, corpo: unknown, sucesso: string, erro: string): Promise<EstadoForm> {
  const res = await apiAdmin(path, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(corpo),
  });
  if (!res.ok) return { ok: false, mensagem: await lerErro(res, erro) };

  // "layout" atualiza também o contador de pendências do menu
  revalidatePath("/admin", "layout");
  return { ok: true, mensagem: sucesso };
}

export async function resolverPendencia(id: string, _estado: EstadoForm, formData: FormData): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(id)) return { ok: false, mensagem: "Pendência inválida." };

  return postar(`/api/admin/pendencias/${encodeURIComponent(id)}/resolver`, { observacao: formData.get("observacao") || null },
    "Pendência marcada como resolvida.", "Não foi possível resolver a pendência.");
}

// Sem uso do estado anterior nem do formulário: o useActionState passa esses argumentos, que são ignorados
export async function tentarNovamente(id: string): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(id)) return { ok: false, mensagem: "Pendência inválida." };

  return postar(`/api/admin/pendencias/${encodeURIComponent(id)}/tentar-novamente`, {},
    "Nova tentativa agendada. Se falhar de novo, a pendência volta a aparecer.", "Não foi possível agendar nova tentativa.");
}

export async function remarcar(id: string, _estado: EstadoForm, formData: FormData): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(id)) return { ok: false, mensagem: "Pendência inválida." };

  const dataHora = formData.get("dataHora");
  if (!dataHora) return { ok: false, mensagem: "Escolha um horário." };
  return postar(`/api/admin/pendencias/${encodeURIComponent(id)}/remarcar`, { dataHora },
    "Consulta remarcada. O paciente vai receber a confirmação por e-mail.", "Não foi possível remarcar.");
}

export async function obterHorarios(id: string): Promise<string[] | { erro: string }> {
  await exigirAdmin();
  if (!ehUuidValido(id)) return { erro: "Pendência inválida." };

  const res = await apiAdmin(`/api/admin/pendencias/${encodeURIComponent(id)}/horarios`);
  if (!res.ok) return { erro: await lerErro(res, "Não foi possível carregar os horários.") };
  return res.json();
}
