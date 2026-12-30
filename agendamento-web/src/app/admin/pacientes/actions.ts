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

export async function salvarCondicoes(pacienteId: string, _estado: EstadoForm, formData: FormData): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId)) return { ok: false, mensagem: "Paciente inválido." };

  // Aceita "1.234,56" / "150,00" (padrão brasileiro) e "150.00"
  const bruto = String(formData.get("valorSessao") ?? "").replace(/[R$\s]/g, "");
  const valor = Number(bruto.includes(",") ? bruto.replace(/\./g, "").replace(",", ".") : bruto);
  if (!Number.isFinite(valor)) return { ok: false, mensagem: "Informe um valor válido, por exemplo 150,00." };

  const idSeguro = encodeURIComponent(pacienteId);
  const res = await apiAdmin(`/api/admin/pacientes/${idSeguro}/condicoes`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      tipo: formData.get("tipo"),
      valorSessao: valor,
      duracaoMinutos: Number(formData.get("duracaoMinutos")),
      ativo: formData.get("ativo") === "on",
    }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível salvar as alterações.") };

  revalidatePath(`/admin/pacientes/${idSeguro}`);
  revalidatePath("/admin/pacientes");
  return { ok: true, mensagem: "Alterações salvas." };
}

export async function registrarEvolucao(pacienteId: string, _estado: EstadoForm, formData: FormData): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId)) return { ok: false, mensagem: "Paciente inválido." };

  const notas = String(formData.get("notas") ?? "").trim();
  if (!notas) return { ok: false, mensagem: "Escreva a evolução antes de salvar." };

  const idSeguro = encodeURIComponent(pacienteId);
  const res = await apiAdmin(`/api/Agendamentos/paciente/${idSeguro}/evolucao`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ notas }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível registrar a evolução.") };

  revalidatePath(`/admin/pacientes/${idSeguro}`);
  return { ok: true, mensagem: "Evolução registrada." };
}

export async function cancelarConsultaAdmin(
  pacienteId: string,
  consultaId: string,
  _estado: EstadoForm,
  formData: FormData
): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId) || !ehUuidValido(consultaId))
    return { ok: false, mensagem: "Identificador inválido." };

  const motivo = String(formData.get("motivo") ?? "").trim() || null;
  const res = await apiAdmin(`/api/admin/consultas/${encodeURIComponent(consultaId)}/cancelar`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ motivo }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível cancelar a consulta.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath(`/admin/pacientes/${encodeURIComponent(pacienteId)}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Consulta cancelada." };
}

export async function obterHorariosReagendamentoAdmin(
  consultaId: string
): Promise<string[] | { erro: string }> {
  await exigirAdmin();
  if (!ehUuidValido(consultaId)) return { erro: "Consulta inválida." };

  const res = await apiAdmin(`/api/admin/consultas/${encodeURIComponent(consultaId)}/horarios-reagendamento`);
  if (!res.ok) return { erro: await lerErro(res, "Não foi possível carregar os horários disponíveis.") };
  return (await res.json()) as string[];
}

export async function reagendarConsultaAdmin(
  pacienteId: string,
  consultaId: string,
  novaDataHora: string
): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId) || !ehUuidValido(consultaId))
    return { ok: false, mensagem: "Identificador inválido." };

  const res = await apiAdmin(`/api/admin/consultas/${encodeURIComponent(consultaId)}/reagendar`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ novaDataHora }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível reagendar a consulta.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath(`/admin/pacientes/${encodeURIComponent(pacienteId)}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Consulta reagendada." };
}

export async function excluirPacienteAdmin(pacienteId: string): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId)) return { ok: false, mensagem: "Paciente inválido." };

  const idSeguro = encodeURIComponent(pacienteId);
  const res = await apiAdmin(`/api/admin/pacientes/${idSeguro}`, { method: "DELETE" });
  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível excluir o paciente.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath("/admin/pacientes");
  revalidatePath(`/admin/pacientes/${idSeguro}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Paciente excluído com sucesso." };
}

export async function restaurarPacienteAdmin(pacienteId: string): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId)) return { ok: false, mensagem: "Paciente inválido." };

  const idSeguro = encodeURIComponent(pacienteId);
  const res = await apiAdmin(`/api/admin/pacientes/${idSeguro}/restaurar`, { method: "POST" });
  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível restaurar o paciente.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath("/admin/pacientes");
  revalidatePath(`/admin/pacientes/${idSeguro}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Paciente restaurado com sucesso." };
}

export async function confirmarPagamentoManualAdmin(
  pacienteId: string,
  consultaId: string,
  _estado: EstadoForm,
  formData: FormData
): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId) || !ehUuidValido(consultaId))
    return { ok: false, mensagem: "Identificador inválido." };

  const formaPagamento = String(formData.get("formaPagamento") ?? "").trim();
  const dataPagamento = String(formData.get("dataPagamento") ?? "").trim();
  const observacao = String(formData.get("observacao") ?? "").trim() || null;
  const notificarEAgenda = formData.get("notificarEAgenda") === "on";
  const aplicarAoPacote = formData.get("aplicarAoPacote") === "true";

  // 15:00Z corresponde a 12:00 em America/Sao_Paulo, evitando virada de dia por fuso no Receita Saúde
  const pagoEm = /^\d{4}-\d{2}-\d{2}$/.test(dataPagamento) ? `${dataPagamento}T15:00:00.000Z` : null;

  const res = await apiAdmin(`/api/admin/consultas/${encodeURIComponent(consultaId)}/confirmar-pagamento`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      formaPagamento,
      pagoEm,
      observacao,
      notificarEAgenda,
      aplicarAoPacote,
    }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível confirmar o pagamento.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath("/admin/faturamento");
  revalidatePath("/admin/pendencias");
  revalidatePath(`/admin/pacientes/${encodeURIComponent(pacienteId)}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Pagamento confirmado manualmente." };
}

export async function reverterPagamentoManualAdmin(
  pacienteId: string,
  consultaId: string,
  _estado: EstadoForm,
  formData: FormData
): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId) || !ehUuidValido(consultaId))
    return { ok: false, mensagem: "Identificador inválido." };

  const motivo = String(formData.get("motivo") ?? "").trim();
  if (!motivo) return { ok: false, mensagem: "Informe o motivo da alteração." };

  const res = await apiAdmin(`/api/admin/consultas/${encodeURIComponent(consultaId)}/reverter-pagamento`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ motivo }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível reverter o pagamento.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath("/admin/faturamento");
  revalidatePath(`/admin/pacientes/${encodeURIComponent(pacienteId)}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Pagamento revertido para pendente." };
}

export async function estornarConsultaPassadaAdmin(
  pacienteId: string,
  consultaId: string,
  _estado: EstadoForm,
  formData: FormData
): Promise<EstadoForm> {
  await exigirAdmin();
  if (!ehUuidValido(pacienteId) || !ehUuidValido(consultaId))
    return { ok: false, mensagem: "Identificador inválido." };

  const motivo = String(formData.get("motivo") ?? "").trim();
  if (!motivo) return { ok: false, mensagem: "Informe o motivo do estorno." };

  const res = await apiAdmin(`/api/admin/consultas/${encodeURIComponent(consultaId)}/estornar-passada`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ motivo }),
  });

  if (!res.ok) return { ok: false, mensagem: await lerErro(res, "Não foi possível estornar a consulta.") };

  const corpo = (await res.json().catch(() => null)) as { mensagem?: string } | null;
  revalidatePath("/admin", "layout");
  revalidatePath("/admin/faturamento");
  revalidatePath(`/admin/pacientes/${encodeURIComponent(pacienteId)}`);
  return { ok: true, mensagem: corpo?.mensagem ?? "Consulta estornada e removida do faturamento." };
}
