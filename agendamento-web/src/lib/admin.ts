// Usado apenas em Server Components e Server Actions (o token nunca vai ao navegador)
import { cache } from "react";
import { getServerSession } from "next-auth";
import { redirect } from "next/navigation";
import { authOptions } from "@/lib/auth";
import { SERVER_API_URL } from "@/lib/api";

// Valida formato UUID antes de interpolar IDs em rotas da API (previne path traversal/SSRF)
const UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export const ehUuidValido = (valor: string): boolean => UUID_REGEX.test(valor);

// Pergunta à API se o usuário é o psicólogo (mesma regra da policy AdminOnly, com o e-mail do banco).
// cache() evita repetir a checagem entre layout e página no mesmo request.
export const exigirAdmin = cache(async () => {
  const session = await getServerSession(authOptions);
  if (!session?.idToken) redirect("/entrar?callbackUrl=/admin");

  const res = await fetch(`${SERVER_API_URL}/api/admin/me`, {
    headers: { Authorization: `Bearer ${session.idToken}` },
    cache: "no-store",
  });
  if (res.status === 401) redirect("/entrar?callbackUrl=/admin");
  if (!res.ok) redirect("/");

  return session;
});

// Verificação silenciosa no servidor para exibir o atalho "Painel Admin" na página pública
// sem disparar requisições 403 no navegador de pacientes comuns.
export const verificarEhAdmin = cache(async (): Promise<boolean> => {
  try {
    const session = await getServerSession(authOptions);
    if (!session?.idToken) return false;
    const res = await fetch(`${SERVER_API_URL}/api/admin/me`, {
      headers: { Authorization: `Bearer ${session.idToken}` },
      cache: "no-store",
    });
    return res.ok;
  } catch {
    return false;
  }
});

// A API revalida a permissão em cada chamada; aqui só anexamos o token da sessão
export async function apiAdmin(path: string, init?: RequestInit) {
  const session = await getServerSession(authOptions);
  if (!session?.idToken) redirect("/entrar?callbackUrl=/admin");
  return fetch(`${SERVER_API_URL}${path}`, {
    ...init,
    headers: {
      ...init?.headers,
      Authorization: `Bearer ${session.idToken}`,
    },
    cache: "no-store",
  });
}

export type Opcoes = {
  valorSessaoPadrao: number;
  valorSessaoSocialPadrao: number;
  duracoesPermitidas: number[];
  valorMinimo: number;
  valorMaximo: number;
};

export type PacienteResumo = {
  id: string;
  nome: string;
  email: string;
  tipo: "Padrao" | "Social";
  valorSessao: number;
  duracaoMinutos: number;
  ativo: boolean;
  ultimaSessao: string | null;
  excluidoEm: string | null;
};

export type PacienteDetalhe = {
  id: string;
  nome: string;
  email: string;
  cpf: string;
  telefoneWhatsApp: string;
  dataNascimento: string;
  cep: string | null;
  enderecoCompleto: string | null;
  nomeContatoEmergencia: string | null;
  numeroContatoEmergencia: string | null;
  dataCadastro: string;
  tipo: "Padrao" | "Social";
  valorSessao: number;
  duracaoMinutos: number;
  ativo: boolean;
  condicoesAtualizadasEm: string | null;
  condicoesAtualizadasPor: string | null;
  excluidoEm: string | null;
  excluidoPor: string | null;
  consultas: {
    id: string;
    dataHora: string;
    dataFim: string;
    duracaoMinutos: number;
    valor: number;
    status: string;
    pagoEm: string | null;
    formaPagamento: string;
    parcelas: number | null;
    pagamentoAlteradoManualmenteEm: string | null;
    pagamentoAlteradoManualmentePor: string | null;
    observacaoPagamento: string | null;
    canceladaEm: string | null;
    canceladaPor: string | null;
    motivoCancelamento: string | null;
    podeCancelar: boolean;
    podeReagendar: boolean;
    podeConfirmarPagamentoManual: boolean;
    podeReverterPagamentoManual: boolean;
    podeEstornarPassada: boolean;
    quantidadeReagendamentos: number;
    dataHoraAnterior: string | null;
    pacoteId: string | null;
    descontoPercentual: number;
  }[];
  evolucoes: { id: string; notas: string; dataRegistro: string }[];
};

export type ConsultaPendenteAdmin = {
  consultaId: string;
  pacienteId: string;
  nomePaciente: string;
  dataHora: string;
  duracaoMinutos: number;
  valor: number;
  expiraEm: string;
  pacoteId: string | null;
};

export type JanelaDto = { dia: number; inicio: string; fim: string };
export type PrecoDuracaoDto = { duracaoMinutos: number; valorPadrao: number; valorSocial: number };

export type Configuracoes = {
  nomeExibicao: string;
  crp: string;
  abordagem: string;
  bio: string;
  modalidade: string;
  valorSessaoPadrao: number;
  valorSessaoSocialPadrao: number;
  duracoesPermitidas: number[];
  duracaoPadraoMinutos: number;
  quantidadeMinimaPacote: number;
  descontoPacotePercentual: number;
  precosDuracao: PrecoDuracaoDto[];
  expediente: JanelaDto[];
  duracoesDisponiveis: number[];
  passoHorarioMinutos: number;
  bioTamanhoMaximo: number;
  valorMinimo: number;
  valorMaximo: number;
  quantidadeMinimaPacoteMin: number;
  quantidadeMinimaPacoteMax: number;
  descontoPacoteMaximo: number;
  duracaoMinimaDescontoPacote: number;
};

export type PeriodoFaturamento = "hoje" | "semana" | "mes" | "ano" | "personalizado";

export type PontoFaturamento = {
  chave: string;
  rotulo: string;
  valor: number;
  quantidade: number;
};

export type DetalheFaturamento = {
  consultaId: string;
  nomeCompleto: string;
  cpf: string;
  data: string;
  dataPagamento: string;
  valor: number;
};

export type FaturamentoResumo = {
  periodo: PeriodoFaturamento;
  dataInicio: string;
  dataFim: string;
  granularidade: "hora" | "dia" | "mes";
  total: number;
  quantidadeSessoesPagas: number;
  ticketMedio: number;
  serie: PontoFaturamento[];
  detalhes: DetalheFaturamento[];
};
