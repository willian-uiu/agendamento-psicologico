"use client";

import { signIn, signOut, useSession } from "next-auth/react";
import { useState, useEffect, useRef, useCallback } from "react";
import { useRouter } from "next/navigation";
import Image from "next/image";
import Link from "next/link";
import {
  ArrowRight,
  Calendar,
  CalendarCheck2,
  Check,
  CheckCircle2,
  Clock,
  Copy,
  CreditCard,
  LayoutDashboard,
  Loader2,
  LogOut,
  QrCode,
  ShieldCheck,
  Sparkles,
  Trash2,
  X,
} from "lucide-react";
import { toast } from "sonner";
import SeletorHorarios from "@/app/components/SeletorHorarios";
import MinhasConsultas from "@/app/components/MinhasConsultas";
import PagamentoCartaoBrick from "@/app/components/PagamentoCartaoBrick";
import ThemeToggle from "@/app/components/ThemeToggle";
import { BrandMark } from "@/components/ui/BrandMark";
import { Button, buttonClasses } from "@/components/ui/Button";
import { Badge } from "@/components/ui/Badge";
import { Alert } from "@/components/ui/Alert";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/Tabs";
import { RadioGroup, RadioGroupCard } from "@/components/ui/RadioGroup";
import { Skeleton } from "@/components/ui/Skeleton";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/Dialog";
import { API_URL, MERCADOPAGO_PUBLIC_KEY, PERFIL_FOTO_URL, formatarMoeda } from "@/lib/api";
import { cn } from "@/lib/cn";

export type PerfilPsicologoPublico = {
  id?: string;
  nomeExibicao: string;
  crp: string;
  abordagem: string;
  bio: string;
  modalidade: string;
  quantidadeMinimaPacote: number;
  descontoPacotePercentual: number;
  maximoSessoesPorPacote: number;
  duracaoMinimaDescontoPacote: number;
  duracoesPermitidas: number[];
};

type OpcaoDuracaoPaciente = {
  duracaoMinutos: number;
  valor: number;
  elegivelDescontoPacote: boolean;
};

type PixPendente = {
  qrCodeBase64: string;
  copiaECola: string;
  tipo: "consulta" | "pacote";
  referenciaId: string;
  consultaIdParaCancelar: string | null;
  horariosReservados: string[];
  quantidadeSessoes: number;
  valorTotal: number;
  expiraEm: number;
};

const CHAVE_RASCUNHO = "agendamento_rascunho_v1";
const PSICOLOGO_ID_PADRAO = "3fa85f64-5717-4562-b3fc-2c963f66afa6";

const formatarPercentual = (valor: number) =>
  Number.isInteger(valor) ? String(valor) : valor.toString().replace(".", ",");

const extrairIniciaisProfissional = (nome?: string): string => {
  if (!nome) return "";
  const partes = nome
    .trim()
    .split(/\s+/)
    .filter((p) => !/^(dr\.?|dra\.?|prof\.?|profa\.?|psic\.?|de|da|do|dos|das)$/i.test(p));
  if (partes.length === 0) return "";
  if (partes.length === 1) return partes[0].slice(0, 2).toUpperCase();
  return `${partes[0][0]}${partes[partes.length - 1][0]}`.toUpperCase();
};

const formatarHorarioChip = (iso: string) =>
  new Date(iso).toLocaleString("pt-BR", {
    timeZone: "America/Sao_Paulo",
    weekday: "short",
    day: "2-digit",
    month: "short",
    hour: "2-digit",
    minute: "2-digit",
  });

type Props = {
  perfilInicial: PerfilPsicologoPublico | null;
  ehAdmin: boolean;
};

export default function AgendamentoClient({ perfilInicial, ehAdmin }: Props) {
  const { data: session, status: statusSessao } = useSession();
  const router = useRouter();

  const [abaAtiva, setAbaAtiva] = useState<"agendar" | "consultas">("agendar");
  const [contagemProximas, setContagemProximas] = useState(0);

  const [perfilPsicologo, setPerfilPsicologo] = useState<PerfilPsicologoPublico | null>(perfilInicial);
  const [erroFotoPerfil, setErroFotoPerfil] = useState(false);
  const [horariosEscolhidos, setHorariosEscolhidos] = useState<string[]>([]);
  const [duracaoSelecionada, setDuracaoSelecionada] = useState<number | null>(null);
  const [rascunhoPendente, setRascunhoPendente] = useState<{ duracao: number | null; horarios: string[] } | null>(null);

  const [perfil, setPerfil] = useState<{
    valorSessao: number;
    duracaoMinutos: number;
    ativo: boolean;
    opcoesDuracao: OpcaoDuracaoPaciente[];
  } | null>(null);
  const [cadastroExcluido, setCadastroExcluido] = useState(false);

  const [pixData, setPixData] = useState<PixPendente | null>(null);
  const [metodoPagamentoAtivo, setMetodoPagamentoAtivo] = useState<"pix" | "cartao">("pix");
  const [pagamentoEmAnalise, setPagamentoEmAnalise] = useState<string | null>(null);
  const [parcelasConfirmadas, setParcelasConfirmadas] = useState<number | null>(null);
  const [pixExpirado, setPixExpirado] = useState(false);
  const [copiado, setCopiado] = useState(false);
  const [agora, setAgora] = useState(() => Date.now());
  const [sessaoExpirada, setSessaoExpirada] = useState(false);

  const cartaoHabilitado = Boolean(MERCADOPAGO_PUBLIC_KEY);

  const [modalCancelarPixAberto, setModalCancelarPixAberto] = useState(false);
  const [cancelandoPix, setCancelandoPix] = useState(false);

  const [isLoading, setIsLoading] = useState(false);
  const [isSuccess, setIsSuccess] = useState(false);
  const [qtdConfirmada, setQtdConfirmada] = useState(1);
  const [pagoSemHorario, setPagoSemHorario] = useState(false);
  const [refreshConsultas, setRefreshConsultas] = useState(0);

  const resumoRef = useRef<HTMLDivElement>(null);

  // Busca perfil público no cliente apenas se SSR não conseguiu carregar
  useEffect(() => {
    if (perfilPsicologo) return;
    fetch(`${API_URL}/api/psicologo/perfil`)
      .then((res) => (res.ok ? res.json() : null))
      .then((dados) => dados && setPerfilPsicologo(dados))
      .catch(console.error);
  }, [perfilPsicologo]);

  // Verificação de cadastro completo, condições do paciente e restauração de rascunho pré-login
  useEffect(() => {
    if (!session?.idToken) return;
    fetch(`${API_URL}/api/pacientes/me`, {
      headers: { Authorization: `Bearer ${session.idToken}` },
    })
      .then(async (res) => {
        if (res.status === 404) {
          router.push("/completar-perfil");
        } else if (res.status === 403) {
          setCadastroExcluido(true);
        } else if (res.ok) {
          const dados = await res.json();
          const opcoes: OpcaoDuracaoPaciente[] = Array.isArray(dados.opcoesDuracao)
            ? dados.opcoesDuracao
            : [
                {
                  duracaoMinutos: dados.duracaoMinutos,
                  valor: dados.valorSessao,
                  elegivelDescontoPacote: dados.duracaoMinutos >= 50,
                },
              ];
          setPerfil({
            valorSessao: dados.valorSessao,
            duracaoMinutos: dados.duracaoMinutos,
            ativo: dados.ativo,
            opcoesDuracao: opcoes,
          });

          try {
            const bruto = sessionStorage.getItem(CHAVE_RASCUNHO);
            if (bruto) {
              const parsed = JSON.parse(bruto) as { duracao?: number; horarios?: string[] };
              if (Array.isArray(parsed.horarios) && parsed.horarios.length > 0) {
                if (typeof parsed.duracao === "number" && opcoes.some((o) => o.duracaoMinutos === parsed.duracao)) {
                  setDuracaoSelecionada(parsed.duracao);
                }
                setRascunhoPendente({
                  duracao: typeof parsed.duracao === "number" ? parsed.duracao : null,
                  horarios: parsed.horarios,
                });
              }
              sessionStorage.removeItem(CHAVE_RASCUNHO);
            }
          } catch {
            // Ignora storage indisponível/corrompido
          }
        }
      })
      .catch(console.error);
  }, [session, router]);

  // Atualiza o contador de próximas sessões na aba "Minhas consultas"
  useEffect(() => {
    if (!session?.idToken) return;
    let ativo = true;
    fetch(`${API_URL}/api/Agendamentos/minhas`, {
      headers: { Authorization: `Bearer ${session.idToken}` },
    })
      .then((res) => (res.ok ? res.json() : null))
      .then((dados) => {
        if (ativo && Array.isArray(dados)) {
          const ativas = dados.filter(
            (c: { futura?: boolean; status?: string }) => c.futura && c.status !== "Cancelada"
          ).length;
          setContagemProximas(ativas);
        }
      })
      .catch(() => {});
    return () => {
      ativo = false;
    };
  }, [session?.idToken, refreshConsultas]);

  // Revalida horários restaurados do pré-login assim que a disponibilidade carregar
  const handleHorariosCarregados = useCallback(
    (disponiveis: string[]) => {
      if (!rascunhoPendente) return;
      const conjunto = new Set(disponiveis);
      const validos = rascunhoPendente.horarios.filter((h) => conjunto.has(h));
      setRascunhoPendente(null);

      if (validos.length > 0) {
        setHorariosEscolhidos(validos);
        const perdidos = rascunhoPendente.horarios.length - validos.length;
        toast.success(
          perdidos > 0
            ? `${validos.length} horário(s) restaurado(s)`
            : "Seus horários escolhidos foram restaurados",
          {
            description:
              perdidos > 0
                ? `${perdidos} horário(s) deixou(aram) de estar disponível(is) enquanto você entrava.`
                : "Confira o valor abaixo e confirme quando estiver pronto(a).",
          }
        );
      } else {
        toast.info("Os horários pré-selecionados não estão mais livres", {
          description: "Escolha novas opções na agenda abaixo.",
        });
      }
    },
    [rascunhoPendente]
  );

  const psicologoId = perfilPsicologo?.id || PSICOLOGO_ID_PADRAO;
  const qtdMinPacote = perfilPsicologo?.quantidadeMinimaPacote ?? 4;
  const descontoConfigurado = perfilPsicologo?.descontoPacotePercentual ?? 0;
  const maximoSessoes = perfilPsicologo?.maximoSessoesPorPacote ?? 10;
  const duracaoMinDesconto = perfilPsicologo?.duracaoMinimaDescontoPacote ?? 50;

  const opcoesDuracaoPublicas = perfilPsicologo?.duracoesPermitidas ?? [50];
  const opcoesDuracaoPaciente = perfil?.opcoesDuracao ?? [];

  const opcaoDuracaoAtiva = session
    ? opcoesDuracaoPaciente.find((o) => o.duracaoMinutos === duracaoSelecionada) ??
      opcoesDuracaoPaciente.find((o) => o.duracaoMinutos === perfil?.duracaoMinutos) ??
      opcoesDuracaoPaciente[0] ??
      null
    : null;

  const duracaoAtiva = session
    ? opcaoDuracaoAtiva?.duracaoMinutos ?? perfil?.duracaoMinutos ?? opcoesDuracaoPublicas[0] ?? 50
    : duracaoSelecionada && opcoesDuracaoPublicas.includes(duracaoSelecionada)
      ? duracaoSelecionada
      : opcoesDuracaoPublicas[0] ?? 50;

  const elegivelDescontoPacote = opcaoDuracaoAtiva
    ? opcaoDuracaoAtiva.elegivelDescontoPacote
    : duracaoAtiva >= duracaoMinDesconto;

  const qtdSelecionada = horariosEscolhidos.length;
  const aplicaDesconto = descontoConfigurado > 0 && elegivelDescontoPacote && qtdSelecionada >= qtdMinPacote;
  const descontoAtivo = aplicaDesconto ? descontoConfigurado : 0;
  const valorUnitarioOriginal = opcaoDuracaoAtiva?.valor ?? perfil?.valorSessao ?? 0;
  const valorUnitarioFinal = aplicaDesconto
    ? Math.max(0.01, Math.round(valorUnitarioOriginal * (1 - descontoAtivo / 100) * 100) / 100)
    : valorUnitarioOriginal;
  const valorTotalOriginal = valorUnitarioOriginal * qtdSelecionada;
  const valorTotalFinal = valorUnitarioFinal * qtdSelecionada;
  const economiaTotal = Math.max(0, valorTotalOriginal - valorTotalFinal);
  const faltamParaDesconto =
    descontoConfigurado > 0 && elegivelDescontoPacote && qtdSelecionada > 0 && qtdSelecionada < qtdMinPacote
      ? qtdMinPacote - qtdSelecionada
      : 0;

  const selecionarDuracao = (novaDuracao: number) => {
    if (novaDuracao === duracaoAtiva) return;
    setDuracaoSelecionada(novaDuracao);
    setHorariosEscolhidos([]);
  };

  const iniciarLoginComRascunho = () => {
    if (horariosEscolhidos.length > 0) {
      try {
        sessionStorage.setItem(
          CHAVE_RASCUNHO,
          JSON.stringify({ duracao: duracaoAtiva, horarios: horariosEscolhidos })
        );
      } catch {
        // Segue o login mesmo sem sessionStorage
      }
    }
    signIn("google", { callbackUrl: "/" });
  };

  const handleAgendar = async () => {
    if (horariosEscolhidos.length === 0) {
      toast.warning("Selecione um horário", {
        description: "Escolha pelo menos um dia e horário na agenda antes de prosseguir.",
      });
      return;
    }

    setIsLoading(true);

    try {
      const ehPacote = horariosEscolhidos.length > 1;
      const endpointAgendamento = ehPacote ? `${API_URL}/api/Agendamentos/pacote` : `${API_URL}/api/Agendamentos`;
      const payloadAgendamento = ehPacote
        ? { psicologoId, datasHoras: horariosEscolhidos, duracaoMinutos: duracaoAtiva }
        : { psicologoId, dataHora: horariosEscolhidos[0], duracaoMinutos: duracaoAtiva };

      const response = await fetch(endpointAgendamento, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${session?.idToken}`,
        },
        body: JSON.stringify(payloadAgendamento),
      });

      if (!response.ok) {
        if (response.status === 401) {
          setSessaoExpirada(true);
          throw new Error("Sua sessão expirou. Entre novamente para continuar.");
        }
        if (response.status === 422) {
          router.push("/completar-perfil");
          throw new Error("Complete seu cadastro antes de agendar uma consulta.");
        }

        let erroMessage = "Erro ao realizar o agendamento.";
        const contentType = response.headers.get("content-type");
        if (contentType && contentType.includes("json")) {
          const erroData = await response.json();
          erroMessage = erroData.detail || erroData.erro || erroMessage;
        }
        throw new Error(erroMessage);
      }

      const dados = await response.json();

      const pixBody = ehPacote ? { pacoteId: dados.pacoteId } : { consultaId: dados.consultaId };
      const pixResponse = await fetch(`${API_URL}/api/Pagamentos/pix`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${session?.idToken}`,
        },
        body: JSON.stringify(pixBody),
      });

      if (!pixResponse.ok) {
        if (pixResponse.status === 401) {
          setSessaoExpirada(true);
          throw new Error("Sua sessão expirou. Entre novamente para continuar.");
        }
        let erroMessage = "Erro ao gerar a cobrança Pix.";
        const contentType = pixResponse.headers.get("content-type");
        if (contentType && contentType.includes("json")) {
          const erroData = await pixResponse.json();
          erroMessage = erroData.detail || erroData.erro || erroMessage;
        }
        throw new Error(erroMessage);
      }

      const pixDados = await pixResponse.json();

      if (pixDados.qrCodeBase64) {
        const consultaIdParaCancelar = ehPacote
          ? (dados.consultas?.[0]?.id ?? null)
          : (dados.consultaId ?? null);

        setQtdConfirmada(horariosEscolhidos.length);
        setMetodoPagamentoAtivo("pix");
        setPagamentoEmAnalise(null);
        setParcelasConfirmadas(null);
        setPixData({
          qrCodeBase64: pixDados.qrCodeBase64,
          copiaECola: pixDados.qrCodeCopiaECola,
          tipo: ehPacote ? "pacote" : "consulta",
          referenciaId: ehPacote ? dados.pacoteId : dados.consultaId,
          consultaIdParaCancelar,
          horariosReservados: [...horariosEscolhidos],
          quantidadeSessoes: horariosEscolhidos.length,
          valorTotal: ehPacote ? dados.valorTotal : dados.valor,
          expiraEm: new Date(dados.expiraEm).getTime(),
        });
        setAgora(Date.now());
        setRefreshConsultas((n) => n + 1);
      } else {
        toast.success("Agendamento concluído!", { description: dados.mensagem });
      }
    } catch (error: unknown) {
      const mensagemErro = error instanceof Error ? error.message : "Erro desconhecido";
      toast.error("Falha no agendamento", { description: mensagemErro });
      console.error(error);
    } finally {
      setIsLoading(false);
    }
  };

  const cancelarReservaPix = async () => {
    if (!pixData?.consultaIdParaCancelar || !session?.idToken) {
      setModalCancelarPixAberto(false);
      setPixData(null);
      return;
    }

    setCancelandoPix(true);
    try {
      const res = await fetch(`${API_URL}/api/Agendamentos/${pixData.consultaIdParaCancelar}/cancelar`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${session.idToken}`,
        },
        body: JSON.stringify({ motivo: "Reserva cancelada pelo paciente antes do pagamento Pix." }),
      });

      const corpo = await res.json().catch(() => null);
      if (!res.ok) {
        toast.error("Não foi possível cancelar a reserva", {
          description: corpo?.detail || corpo?.erro || "Tente novamente.",
        });
        return;
      }

      toast.success("Reserva cancelada", {
        description: "Os horários foram liberados. Você pode escolher novas opções.",
      });
      setModalCancelarPixAberto(false);
      setPixData(null);
      setPagamentoEmAnalise(null);
      setParcelasConfirmadas(null);
      setMetodoPagamentoAtivo("pix");
      setHorariosEscolhidos([]);
      setRefreshConsultas((n) => n + 1);
    } catch {
      toast.error("Falha na conexão", { description: "Não foi possível comunicar com o servidor." });
    } finally {
      setCancelandoPix(false);
    }
  };

  const idTokenRef = useRef(session?.idToken);
  useEffect(() => {
    idTokenRef.current = session?.idToken;
  }, [session?.idToken]);

  const refIdPix = pixData?.referenciaId;
  const tipoPix = pixData?.tipo;
  const expiraEmPix = pixData?.expiraEm;

  useEffect(() => {
    if (!refIdPix || !tipoPix || !expiraEmPix) return;

    const relogio = setInterval(() => {
      setAgora(Date.now());
      if (Date.now() > expiraEmPix + 60_000) {
        setPixExpirado(true);
        setPixData(null);
      }
    }, 1000);

    const statusUrl =
      tipoPix === "pacote"
        ? `${API_URL}/api/Agendamentos/pacotes/${refIdPix}/status`
        : `${API_URL}/api/Agendamentos/${refIdPix}/status`;

    const consulta = setInterval(async () => {
      try {
        const response = await fetch(statusUrl, {
          headers: { Authorization: `Bearer ${idTokenRef.current}` },
        });

        if (response.status === 401) {
          setSessaoExpirada(true);
          return;
        }
        if (response.ok) {
          const { status } = await response.json();
          if (status === "Paga" || status === "Confirmada" || status === "AguardandoRemarcacao") {
            setPagoSemHorario(status === "AguardandoRemarcacao");
            setIsSuccess(true);
            setPixData(null);
            setPagamentoEmAnalise(null);
            setHorariosEscolhidos([]);
            setRefreshConsultas((n) => n + 1);
          }
        }
      } catch (err) {
        console.error("Erro ao verificar status do pagamento", err);
      }
    }, 3000);

    return () => {
      clearInterval(relogio);
      clearInterval(consulta);
    };
  }, [refIdPix, tipoPix, expiraEmPix]);

  const copiarCodigoPix = async () => {
    if (!pixData) return;
    try {
      await navigator.clipboard.writeText(pixData.copiaECola);
      setCopiado(true);
      toast.success("Código Pix copiado");
      setTimeout(() => setCopiado(false), 2500);
    } catch {
      toast.error("Não foi possível copiar", { description: "Selecione o código e copie manualmente." });
    }
  };

  const recomecar = () => {
    setPixExpirado(false);
    setIsSuccess(false);
    setPagoSemHorario(false);
    setPagamentoEmAnalise(null);
    setParcelasConfirmadas(null);
    setMetodoPagamentoAtivo("pix");
    setHorariosEscolhidos([]);
  };

  const handleCartaoAprovado = useCallback((parcelas: number, aguardandoRemarcacao: boolean) => {
    setParcelasConfirmadas(parcelas);
    setPagoSemHorario(aguardandoRemarcacao);
    setPagamentoEmAnalise(null);
    setIsSuccess(true);
    setPixData(null);
    setHorariosEscolhidos([]);
    setRefreshConsultas((n) => n + 1);
  }, []);

  const handleCartaoEmAnalise = useCallback((mensagem: string) => {
    setPagamentoEmAnalise(mensagem);
  }, []);

  const handleSessaoExpiradaCartao = useCallback(() => {
    setSessaoExpirada(true);
  }, []);

  const segundosRestantes = pixData ? Math.max(0, Math.floor((pixData.expiraEm - agora) / 1000)) : 0;
  const contador = `${String(Math.floor(segundosRestantes / 60)).padStart(2, "0")}:${String(
    segundosRestantes % 60
  ).padStart(2, "0")}`;
  const tempoCritico = segundosRestantes > 0 && segundosRestantes < 180;

  const etapaAtual = isSuccess ? 3 : pixData ? 2 : 1;
  const progressoPacotePct =
    descontoConfigurado > 0 && elegivelDescontoPacote && qtdMinPacote > 0
      ? Math.min(100, Math.round((qtdSelecionada / qtdMinPacote) * 100))
      : 0;

  const mostrarBarraMobile = abaAtiva === "agendar" && !pixData && !isSuccess && !pixExpirado && qtdSelecionada > 0;

  return (
    <div className={cn("min-h-screen flex flex-col", mostrarBarraMobile && "pb-24 lg:pb-0")}>
      <a
        href="#conteudo-principal"
        className="sr-only focus:not-sr-only focus:fixed focus:top-3 focus:left-3 focus:z-50 focus:rounded-xl focus:bg-brand focus:px-4 focus:py-2.5 focus:text-sm focus:font-medium focus:text-brand-fg focus:shadow-lg"
      >
        Pular para o conteúdo principal
      </a>

      {/* Header sticky */}
      <header className="sticky top-0 z-30 border-b border-line bg-surface/90 backdrop-blur-md">
        <div className="mx-auto flex max-w-6xl items-center justify-between gap-3 px-4 sm:px-6 py-3">
          <Link
            href="/"
            className="min-w-0 rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            <BrandMark
              compacto
              titulo={perfilPsicologo?.nomeExibicao ?? "Consultório de Psicologia"}
              subtitulo={perfilPsicologo?.crp ? `CRP ${perfilPsicologo.crp}` : "Agendamento online"}
            />
          </Link>

          <div className="flex items-center gap-2 sm:gap-3 shrink-0">
            {ehAdmin && (
              <Link href="/admin" className={buttonClasses({ variant: "secondary", size: "sm" })}>
                <LayoutDashboard className="h-4 w-4" aria-hidden="true" />
                <span className="hidden sm:inline">Painel Admin</span>
              </Link>
            )}

            <ThemeToggle />

            {statusSessao === "loading" ? (
              <Skeleton className="h-9 w-28 rounded-xl" />
            ) : session ? (
              <div className="flex items-center gap-2.5 pl-1">
                <div className="hidden md:flex flex-col text-right leading-tight">
                  <span className="text-xs font-semibold text-ink truncate max-w-[160px]">
                    {session.user?.name}
                  </span>
                  <span className="text-[11px] text-ink-muted truncate max-w-[160px]">
                    {session.user?.email}
                  </span>
                </div>
                {session.user?.image && (
                  <Image
                    src={session.user.image}
                    alt=""
                    width={36}
                    height={36}
                    className="h-9 w-9 rounded-full border border-line object-cover"
                  />
                )}
                <Button
                  variant="ghost"
                  size="sm"
                  onClick={() => signOut()}
                  aria-label="Sair da conta"
                  className="text-danger-text hover:bg-danger-soft hover:text-danger-text"
                >
                  <LogOut className="h-4 w-4" aria-hidden="true" />
                  <span className="hidden sm:inline">Sair</span>
                </Button>
              </div>
            ) : (
              <Button size="sm" onClick={iniciarLoginComRascunho}>
                Entrar
              </Button>
            )}
          </div>
        </div>
      </header>

      <main id="conteudo-principal" className="mx-auto w-full max-w-6xl flex-1 px-4 sm:px-6 py-6 sm:py-9 space-y-7">
        {/* Alerta de sessão expirada */}
        {session && (sessaoExpirada || session.erro === "RenovacaoFalhou") && (
          <Alert variant="amber" title="Sua sessão expirou">
            <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
              <p>Entre novamente com sua conta Google para continuar o agendamento com segurança.</p>
              <Button size="sm" onClick={() => signIn("google", { callbackUrl: "/" })}>
                Entrar novamente
              </Button>
            </div>
          </Alert>
        )}

        {/* Hero Editorial do Profissional */}
        <section
          aria-labelledby="perfil-profissional-titulo"
          className="relative overflow-hidden rounded-3xl border border-line bg-surface p-6 sm:p-8 shadow-[0_2px_10px_rgba(15,23,42,0.04)]"
        >
          <div className="flex flex-col md:flex-row items-center md:items-start gap-6 md:gap-8 text-center md:text-left">
            <div className="relative flex h-28 w-28 sm:h-32 sm:w-32 shrink-0 items-center justify-center overflow-hidden rounded-full border-4 border-surface-subtle shadow-sm bg-brand-soft text-brand">
              {PERFIL_FOTO_URL && !erroFotoPerfil ? (
                <Image
                  src={PERFIL_FOTO_URL}
                  alt={perfilPsicologo ? `Retrato de ${perfilPsicologo.nomeExibicao}` : "Foto do profissional"}
                  fill
                  sizes="(min-width: 640px) 128px, 112px"
                  unoptimized
                  priority
                  onError={() => setErroFotoPerfil(true)}
                  className="object-cover object-center"
                />
              ) : (
                <span aria-hidden="true" className="font-serif text-3xl sm:text-4xl font-semibold tracking-tight select-none">
                  {extrairIniciaisProfissional(perfilPsicologo?.nomeExibicao) || "Ψ"}
                </span>
              )}
            </div>

            {perfilPsicologo ? (
              <div className="flex-1 min-w-0 space-y-3">
                <div>
                  <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted">
                    Atendimento Psicológico
                  </p>
                  <h1
                    id="perfil-profissional-titulo"
                    className="font-serif text-2xl sm:text-3xl font-semibold tracking-tight text-ink mt-1"
                  >
                    {perfilPsicologo.nomeExibicao}
                  </h1>
                </div>

                <div className="flex flex-wrap items-center justify-center md:justify-start gap-2">
                  <Badge variant="brand">CRP {perfilPsicologo.crp}</Badge>
                  {perfilPsicologo.modalidade && (
                    <Badge variant="default">{perfilPsicologo.modalidade}</Badge>
                  )}
                  {perfilPsicologo.duracoesPermitidas?.length > 0 && (
                    <Badge variant="outline">
                      Sessões: {perfilPsicologo.duracoesPermitidas.join(" · ")} min
                    </Badge>
                  )}
                  {descontoConfigurado > 0 && (
                    <Badge variant="sage">
                      <Sparkles className="h-3 w-3" aria-hidden="true" />
                      Pacote {qtdMinPacote}+ sessões ({duracaoMinDesconto}+ min): {formatarPercentual(descontoConfigurado)}% OFF
                    </Badge>
                  )}
                </div>

                {perfilPsicologo.abordagem && (
                  <p className="text-sm font-semibold text-ink-secondary">{perfilPsicologo.abordagem}</p>
                )}

                {perfilPsicologo.bio && (
                  <p className="text-sm text-ink-muted leading-relaxed max-w-2xl whitespace-pre-line mx-auto md:mx-0">
                    {perfilPsicologo.bio}
                  </p>
                )}
              </div>
            ) : (
              <div className="w-full max-w-lg space-y-3" aria-busy="true">
                <Skeleton className="h-4 w-36 mx-auto md:mx-0" />
                <Skeleton className="h-8 w-64 mx-auto md:mx-0" />
                <div className="flex gap-2 justify-center md:justify-start">
                  <Skeleton className="h-6 w-24 rounded-full" />
                  <Skeleton className="h-6 w-32 rounded-full" />
                </div>
                <Skeleton className="h-14 w-full" />
              </div>
            )}
          </div>

          {/* Como funciona (para visitantes antes do login) */}
          {!session && statusSessao !== "loading" && (
            <div className="mt-7 pt-6 border-t border-line grid grid-cols-1 sm:grid-cols-3 gap-4 text-left">
              {[
                {
                  passo: "1",
                  titulo: "Explore a agenda livre",
                  texto: "Escolha a duração e os dias que fazem sentido para sua rotina — avulso ou pacote.",
                },
                {
                  passo: "2",
                  titulo: "Entre com sua conta Google",
                  texto: "Suas escolhas ficam salvas. Após entrar, você vê o valor da sua modalidade.",
                },
                {
                  passo: "3",
                  titulo: cartaoHabilitado ? "Confirme via Pix ou cartão" : "Confirme via Pix",
                  texto: "Pagamento rápido e seguro, com convite enviado automaticamente ao seu e-mail.",
                },
              ].map((item) => (
                <div key={item.passo} className="flex items-start gap-3 rounded-2xl bg-surface-subtle/60 border border-line/80 p-3.5">
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-brand text-brand-fg text-xs font-bold tabular-nums">
                    {item.passo}
                  </span>
                  <div>
                    <p className="text-sm font-semibold text-ink">{item.titulo}</p>
                    <p className="text-xs text-ink-muted mt-0.5 leading-relaxed">{item.texto}</p>
                  </div>
                </div>
              ))}
            </div>
          )}
        </section>

        {/* Área Principal */}
        {session && cadastroExcluido ? (
          <Alert variant="amber" title="Cadastro indisponível">
            Seu cadastro não está disponível para agendamentos no momento. Entre em contato diretamente com o
            consultório para mais informações ou reativação.
          </Alert>
        ) : session && perfil && !perfil.ativo ? (
          <Alert variant="amber" title="Agendamento indisponível">
            Seu cadastro está desativado no momento. Entre em contato com o consultório para reativar seus agendamentos.
          </Alert>
        ) : (
          <Tabs
            value={session ? abaAtiva : "agendar"}
            onValueChange={(v) => setAbaAtiva(v as "agendar" | "consultas")}
          >
            {session && (
              <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
                <TabsList aria-label="Seções do paciente">
                  <TabsTrigger value="agendar">
                    <Calendar className="h-4 w-4" aria-hidden="true" />
                    Agendar sessão
                  </TabsTrigger>
                  <TabsTrigger value="consultas">
                    <CalendarCheck2 className="h-4 w-4" aria-hidden="true" />
                    Minhas consultas
                    {contagemProximas > 0 && (
                      <span className="ml-0.5 inline-flex h-5 min-w-5 items-center justify-center rounded-full bg-brand-soft px-1.5 text-[11px] font-bold text-ink tabular-nums">
                        {contagemProximas}
                      </span>
                    )}
                  </TabsTrigger>
                </TabsList>

                {/* Stepper discreto durante o fluxo de agendamento */}
                {abaAtiva === "agendar" && !pixExpirado && (
                  <nav aria-label="Etapas do agendamento" className="hidden sm:flex items-center gap-2 text-xs">
                    {[
                      { num: 1, rotulo: "Horários" },
                      { num: 2, rotulo: cartaoHabilitado ? "Pagamento" : "Pagamento Pix" },
                      { num: 3, rotulo: "Confirmação" },
                    ].map((step, i) => {
                      const concluido = etapaAtual > step.num;
                      const atual = etapaAtual === step.num;
                      return (
                        <div key={step.num} className="flex items-center gap-2">
                          {i > 0 && <span className="h-px w-5 bg-line-strong/60" aria-hidden="true" />}
                          <span
                            aria-current={atual ? "step" : undefined}
                            className={cn(
                              "inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 font-medium transition-colors",
                              atual
                                ? "bg-brand text-brand-fg"
                                : concluido
                                  ? "bg-sage-soft text-sage-text"
                                  : "text-ink-muted"
                            )}
                          >
                            <span className="tabular-nums font-bold">
                              {concluido ? <Check className="h-3 w-3" aria-hidden="true" /> : step.num}
                            </span>
                            {step.rotulo}
                          </span>
                        </div>
                      );
                    })}
                  </nav>
                )}
              </div>
            )}

            <TabsContent value="agendar" className="mt-5">
              {pixExpirado ? (
                <div
                  role="status"
                  className="mx-auto max-w-xl rounded-3xl border border-line bg-surface p-8 sm:p-10 text-center space-y-4 animate-fade-in"
                >
                  <div className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-amber-soft text-amber-text border border-amber-border">
                    <Clock className="h-7 w-7" aria-hidden="true" />
                  </div>
                  <h2 className="font-serif text-2xl font-semibold text-ink">Esta reserva expirou</h2>
                  <p className="text-sm text-ink-muted leading-relaxed">
                    O prazo para pagamento terminou e os horários voltaram para a agenda. Escolha novamente para gerar uma nova cobrança.
                  </p>
                  <div className="pt-2">
                    <Button size="lg" onClick={recomecar}>
                      Escolher novos horários
                    </Button>
                  </div>
                </div>
              ) : isSuccess && pagoSemHorario ? (
                <div
                  role="status"
                  className="mx-auto max-w-xl rounded-3xl border border-amber-border bg-amber-soft p-8 sm:p-10 text-center space-y-4 animate-fade-in"
                >
                  <h2 className="font-serif text-2xl font-semibold text-amber-text">Pagamento recebido</h2>
                  <p className="text-sm text-amber-text leading-relaxed">
                    Seu pagamento chegou após o prazo de reserva e ao menos um dos horários escolhidos já foi ocupado.
                    O consultório entrará em contato para remarcar ou devolver o valor. Você também receberá um e-mail.
                  </p>
                  <div className="pt-2 flex flex-wrap justify-center gap-3">
                    <Button variant="secondary" onClick={() => setAbaAtiva("consultas")}>
                      Ver minhas consultas
                    </Button>
                  </div>
                </div>
              ) : isSuccess ? (
                <div
                  role="status"
                  className="mx-auto max-w-xl rounded-3xl border border-sage-border bg-surface p-8 sm:p-10 text-center space-y-5 shadow-xs animate-fade-in"
                >
                  <div className="mx-auto flex h-16 w-16 items-center justify-center rounded-full bg-sage-soft text-sage-text border border-sage-border">
                    <CheckCircle2 className="h-8 w-8" aria-hidden="true" />
                  </div>
                  <div className="space-y-2">
                    <h2 className="font-serif text-2xl sm:text-3xl font-semibold text-ink">
                      Agendamento confirmado!
                    </h2>
                    <p className="text-sm text-ink-muted leading-relaxed">
                      {qtdConfirmada > 1
                        ? `Seu pacote de ${qtdConfirmada} sessões está confirmado. Enviamos os convites para o seu e-mail para adicionar à sua agenda.`
                        : "Sua consulta está confirmada. Enviamos um e-mail com o convite para adicionar à sua agenda."}
                      {parcelasConfirmadas && parcelasConfirmadas > 1
                        ? ` Pagamento aprovado no cartão de crédito em ${parcelasConfirmadas}×.`
                        : ""}
                    </p>
                  </div>
                  <div className="pt-2 flex flex-wrap justify-center gap-3">
                    <Button
                      variant="primary"
                      onClick={() => {
                        recomecar();
                        setAbaAtiva("consultas");
                      }}
                    >
                      Ver minhas consultas
                    </Button>
                    <Button variant="secondary" onClick={recomecar}>
                      Fazer novo agendamento
                    </Button>
                  </div>
                </div>
              ) : pixData && pagamentoEmAnalise ? (
                <div
                  role="status"
                  className="mx-auto max-w-xl rounded-3xl border border-amber-border bg-surface p-8 sm:p-10 text-center space-y-5 shadow-xs animate-fade-in"
                >
                  <div className="mx-auto flex h-16 w-16 items-center justify-center rounded-full bg-amber-soft text-amber-text border border-amber-border">
                    <Clock className="h-8 w-8" aria-hidden="true" />
                  </div>
                  <div className="space-y-2">
                    <Badge variant="amber" className="mx-auto">
                      <Loader2 className="h-3.5 w-3.5 animate-spin" aria-hidden="true" />
                      Em análise pela operadora
                    </Badge>
                    <h2 className="font-serif text-2xl font-semibold text-ink">Pagamento em análise</h2>
                    <p className="text-sm text-ink-muted leading-relaxed">{pagamentoEmAnalise}</p>
                    <p className="text-xs text-ink-muted">
                      Esta tela atualiza automaticamente se a aprovação ocorrer enquanto você aguarda.
                    </p>
                  </div>
                  <div className="pt-2 flex flex-wrap justify-center gap-3">
                    <Button
                      variant="primary"
                      onClick={() => {
                        setAbaAtiva("consultas");
                      }}
                    >
                      Ver minhas consultas
                    </Button>
                    <Button variant="secondary" onClick={() => setPagamentoEmAnalise(null)}>
                      Voltar ao pagamento
                    </Button>
                  </div>
                </div>
              ) : pixData ? (
                <div className="mx-auto max-w-2xl rounded-3xl border border-line bg-surface p-6 sm:p-8 shadow-xs space-y-6 animate-fade-in">
                  <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3 border-b border-line pb-5">
                    <div className="flex items-center gap-3">
                      <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-sage-soft text-sage-text border border-sage-border">
                        {metodoPagamentoAtivo === "cartao" ? (
                          <CreditCard className="h-5 w-5" aria-hidden="true" />
                        ) : (
                          <QrCode className="h-5 w-5" aria-hidden="true" />
                        )}
                      </div>
                      <div>
                        <h2 className="font-serif text-xl sm:text-2xl font-semibold text-ink">
                          {cartaoHabilitado ? "Finalize o pagamento" : "Finalize via Pix"}
                        </h2>
                        <p className="text-xs text-ink-muted mt-0.5 flex items-center gap-1.5">
                          <Loader2 className="h-3.5 w-3.5 animate-spin" aria-hidden="true" />
                          {metodoPagamentoAtivo === "cartao"
                            ? "Aprovação imediata ou acompanhamento automático"
                            : "Confirmamos automaticamente assim que o pagamento cair"}
                        </p>
                      </div>
                    </div>

                    <Badge variant={tempoCritico ? "amber" : "brand"} className="self-start sm:self-center py-1 px-3 text-xs tabular-nums">
                      <Clock className="h-3.5 w-3.5" aria-hidden="true" />
                      Expira em {contador}
                    </Badge>
                  </div>

                  {cartaoHabilitado ? (
                    <Tabs
                      value={metodoPagamentoAtivo}
                      onValueChange={(v) => setMetodoPagamentoAtivo(v as "pix" | "cartao")}
                    >
                      <TabsList aria-label="Forma de pagamento" className="grid w-full grid-cols-2">
                        <TabsTrigger value="pix">
                          <QrCode className="h-4 w-4" aria-hidden="true" />
                          Pix
                        </TabsTrigger>
                        <TabsTrigger value="cartao">
                          <CreditCard className="h-4 w-4" aria-hidden="true" />
                          Cartão de crédito
                        </TabsTrigger>
                      </TabsList>

                      <TabsContent value="pix" className="mt-5">
                        <div className="grid grid-cols-1 md:grid-cols-[224px_1fr] gap-6 items-start">
                          <div className="flex flex-col items-center">
                            <div className="rounded-2xl bg-white p-3 shadow-xs border border-line">
                              <Image
                                src={`data:image/png;base64,${pixData.qrCodeBase64}`}
                                alt="QR Code para pagamento Pix"
                                width={200}
                                height={200}
                                className="rounded-lg"
                              />
                            </div>
                            <p className="mt-2.5 text-lg font-bold text-ink tabular-nums">
                              {formatarMoeda(pixData.valorTotal)}
                            </p>
                            <p className="text-xs text-ink-muted">
                              {pixData.quantidadeSessoes === 1
                                ? "1 sessão reservada"
                                : `Pacote com ${pixData.quantidadeSessoes} sessões`}
                            </p>
                          </div>

                          <div className="space-y-4">
                            <div>
                              <label htmlFor="pix-copia-e-cola" className="block text-sm font-medium text-ink mb-1.5">
                                Pix Copia e Cola
                              </label>
                              <div className="flex gap-2">
                                <input
                                  id="pix-copia-e-cola"
                                  type="text"
                                  readOnly
                                  value={pixData.copiaECola}
                                  onFocus={(e) => e.target.select()}
                                  className="w-full rounded-xl border border-line-strong/70 bg-surface-subtle px-3 py-2.5 text-xs font-mono text-ink focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                                />
                                <Button variant="primary" onClick={copiarCodigoPix} className="shrink-0 min-w-28">
                                  {copiado ? (
                                    <>
                                      <Check className="h-4 w-4" aria-hidden="true" />
                                      Copiado
                                    </>
                                  ) : (
                                    <>
                                      <Copy className="h-4 w-4" aria-hidden="true" />
                                      Copiar
                                    </>
                                  )}
                                </Button>
                              </div>
                              <p aria-live="polite" className="sr-only">
                                {copiado ? "Código Pix copiado para a área de transferência." : ""}
                              </p>
                            </div>

                            {pixData.horariosReservados.length > 0 && (
                              <div className="rounded-2xl border border-line bg-surface-subtle/60 p-3.5 space-y-2">
                                <p className="text-xs font-semibold uppercase tracking-wide text-ink-muted">
                                  Horários reservados
                                </p>
                                <ul className="flex flex-wrap gap-1.5">
                                  {pixData.horariosReservados.map((h) => (
                                    <li
                                      key={h}
                                      className="rounded-lg border border-line bg-surface px-2.5 py-1 text-xs font-medium text-ink capitalize tabular-nums"
                                    >
                                      {formatarHorarioChip(h)}
                                    </li>
                                  ))}
                                </ul>
                              </div>
                            )}
                          </div>
                        </div>
                      </TabsContent>

                      <TabsContent value="cartao" className="mt-5 space-y-5">
                        <div className="flex flex-wrap items-center justify-between gap-2 rounded-2xl border border-line bg-surface-subtle/60 px-4 py-3">
                          <div>
                            <p className="text-xs font-semibold uppercase tracking-wide text-ink-muted">
                              {pixData.quantidadeSessoes === 1
                                ? "1 sessão reservada"
                                : `Pacote com ${pixData.quantidadeSessoes} sessões`}
                            </p>
                            {pixData.horariosReservados.length > 0 && (
                              <p className="text-xs text-ink-secondary mt-0.5 capitalize tabular-nums">
                                {pixData.horariosReservados.map(formatarHorarioChip).join(" · ")}
                              </p>
                            )}
                          </div>
                          <p className="font-serif text-xl font-semibold text-ink tabular-nums">
                            {formatarMoeda(pixData.valorTotal)}
                          </p>
                        </div>

                        <PagamentoCartaoBrick
                          tipo={pixData.tipo}
                          referenciaId={pixData.referenciaId}
                          valorTotal={pixData.valorTotal}
                          emailInicial={session?.user?.email}
                          idToken={session?.idToken}
                          onAprovado={handleCartaoAprovado}
                          onEmAnalise={handleCartaoEmAnalise}
                          onSessaoExpirada={handleSessaoExpiradaCartao}
                        />
                      </TabsContent>
                    </Tabs>
                  ) : (
                    <div className="grid grid-cols-1 md:grid-cols-[224px_1fr] gap-6 items-start">
                      <div className="flex flex-col items-center">
                        <div className="rounded-2xl bg-white p-3 shadow-xs border border-line">
                          <Image
                            src={`data:image/png;base64,${pixData.qrCodeBase64}`}
                            alt="QR Code para pagamento Pix"
                            width={200}
                            height={200}
                            className="rounded-lg"
                          />
                        </div>
                        <p className="mt-2.5 text-lg font-bold text-ink tabular-nums">
                          {formatarMoeda(pixData.valorTotal)}
                        </p>
                        <p className="text-xs text-ink-muted">
                          {pixData.quantidadeSessoes === 1
                            ? "1 sessão reservada"
                            : `Pacote com ${pixData.quantidadeSessoes} sessões`}
                        </p>
                      </div>

                      <div className="space-y-4">
                        <div>
                          <label htmlFor="pix-copia-e-cola" className="block text-sm font-medium text-ink mb-1.5">
                            Pix Copia e Cola
                          </label>
                          <div className="flex gap-2">
                            <input
                              id="pix-copia-e-cola"
                              type="text"
                              readOnly
                              value={pixData.copiaECola}
                              onFocus={(e) => e.target.select()}
                              className="w-full rounded-xl border border-line-strong/70 bg-surface-subtle px-3 py-2.5 text-xs font-mono text-ink focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                            />
                            <Button variant="primary" onClick={copiarCodigoPix} className="shrink-0 min-w-28">
                              {copiado ? (
                                <>
                                  <Check className="h-4 w-4" aria-hidden="true" />
                                  Copiado
                                </>
                              ) : (
                                <>
                                  <Copy className="h-4 w-4" aria-hidden="true" />
                                  Copiar
                                </>
                              )}
                            </Button>
                          </div>
                          <p aria-live="polite" className="sr-only">
                            {copiado ? "Código Pix copiado para a área de transferência." : ""}
                          </p>
                        </div>

                        {pixData.horariosReservados.length > 0 && (
                          <div className="rounded-2xl border border-line bg-surface-subtle/60 p-3.5 space-y-2">
                            <p className="text-xs font-semibold uppercase tracking-wide text-ink-muted">
                              Horários reservados
                            </p>
                            <ul className="flex flex-wrap gap-1.5">
                              {pixData.horariosReservados.map((h) => (
                                <li
                                  key={h}
                                  className="rounded-lg border border-line bg-surface px-2.5 py-1 text-xs font-medium text-ink capitalize tabular-nums"
                                >
                                  {formatarHorarioChip(h)}
                                </li>
                              ))}
                            </ul>
                          </div>
                        )}
                      </div>
                    </div>
                  )}

                  <div className="pt-4 border-t border-line flex flex-col sm:flex-row sm:items-center sm:justify-between gap-2">
                    <p className="text-xs text-ink-muted flex items-center gap-1.5">
                      <ShieldCheck className="h-4 w-4 text-sage-text shrink-0" aria-hidden="true" />
                      Pagamento processado via Mercado Pago
                    </p>
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={() => setModalCancelarPixAberto(true)}
                      className="text-danger-text hover:bg-danger-soft hover:text-danger-text self-start sm:self-auto"
                    >
                      <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                      Cancelar e trocar horários
                    </Button>
                  </div>
                </div>
              ) : session && !perfil ? (
                <div
                  className="rounded-2xl border border-line bg-surface p-6 space-y-4"
                  aria-busy="true"
                  aria-label="Carregando opções de agendamento"
                >
                  <Skeleton className="h-5 w-52" />
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                    {[1, 2, 3].map((i) => (
                      <Skeleton key={i} className="h-18 rounded-xl" />
                    ))}
                  </div>
                </div>
              ) : (
                /* Etapa 1: Duração + Calendário/Horários (esquerda) + Resumo Sticky (direita) */
                <div className="grid grid-cols-1 lg:grid-cols-[1fr_340px] gap-6 items-start">
                  <div className="space-y-6 min-w-0">
                    {/* Seletor de Duração */}
                    {(session ? opcoesDuracaoPaciente.length > 0 : opcoesDuracaoPublicas.length > 1) && (
                      <section
                        aria-labelledby="duracao-sessao-titulo"
                        className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-[0_1px_2px_rgba(15,23,42,0.04)] space-y-3.5"
                      >
                        <div>
                          <h2 id="duracao-sessao-titulo" className="font-serif text-lg sm:text-xl font-semibold text-ink">
                            {(session ? opcoesDuracaoPaciente.length : opcoesDuracaoPublicas.length) > 1
                              ? "Duração da sessão"
                              : "Duração configurada"}
                          </h2>
                          <p className="text-xs sm:text-sm text-ink-muted mt-0.5">
                            {session
                              ? "Os horários livres e o valor são atualizados automaticamente conforme o tempo escolhido."
                              : "Escolha a duração desejada para explorar os horários livres. Valores são exibidos após o login."}
                          </p>
                        </div>

                        <RadioGroup
                          aria-label="Duração da sessão"
                          value={String(duracaoAtiva)}
                          onValueChange={(v) => selecionarDuracao(Number(v))}
                          className="grid-cols-2 sm:grid-cols-3"
                        >
                          {session
                            ? opcoesDuracaoPaciente.map((opcao) => (
                                <RadioGroupCard key={opcao.duracaoMinutos} value={String(opcao.duracaoMinutos)}>
                                  <span className="block text-sm font-bold tabular-nums">
                                    {opcao.duracaoMinutos} minutos
                                  </span>
                                  <span className="block text-xs font-medium mt-0.5 tabular-nums text-ink-secondary group-data-[state=checked]:text-brand-fg/90">
                                    {formatarMoeda(opcao.valor)}
                                  </span>
                                  {descontoConfigurado > 0 && !opcao.elegivelDescontoPacote && (
                                    <span className="block text-[11px] mt-1 text-amber-text group-data-[state=checked]:text-brand-fg/80">
                                      Sem desconto de pacote
                                    </span>
                                  )}
                                </RadioGroupCard>
                              ))
                            : opcoesDuracaoPublicas.map((min) => (
                                <RadioGroupCard key={min} value={String(min)}>
                                  <span className="block text-sm font-bold tabular-nums">{min} minutos</span>
                                  {descontoConfigurado > 0 && min < duracaoMinDesconto && (
                                    <span className="block text-[11px] mt-1 text-amber-text group-data-[state=checked]:text-brand-fg/80">
                                      Sem desconto de pacote
                                    </span>
                                  )}
                                </RadioGroupCard>
                              ))}
                        </RadioGroup>
                      </section>
                    )}

                    {/* Calendário Mensal + Horários */}
                    <SeletorHorarios
                      psicologoId={psicologoId}
                      idToken={session?.idToken}
                      refreshKey={refreshConsultas}
                      horariosSelecionados={horariosEscolhidos}
                      onAlterarSelecao={setHorariosEscolhidos}
                      onHorariosCarregados={handleHorariosCarregados}
                      duracaoMinutos={duracaoAtiva}
                      maximoSessoes={maximoSessoes}
                      quantidadeMinimaPacote={qtdMinPacote}
                      descontoPacotePercentual={descontoConfigurado}
                      elegivelDescontoPacote={elegivelDescontoPacote}
                      duracaoMinimaDescontoPacote={duracaoMinDesconto}
                    />
                  </div>

                  {/* Painel de Resumo Sticky (Desktop) */}
                  <aside
                    ref={resumoRef}
                    aria-label="Resumo do agendamento"
                    className="lg:sticky lg:top-20 rounded-2xl border border-line bg-surface p-5 shadow-[0_2px_10px_rgba(15,23,42,0.05)] space-y-4"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <h3 className="font-serif text-lg font-semibold text-ink">
                        {qtdSelecionada === 0
                          ? "Seu resumo"
                          : qtdSelecionada === 1
                            ? "1 sessão escolhida"
                            : `Pacote · ${qtdSelecionada} sessões`}
                      </h3>
                      {qtdSelecionada > 1 && (
                        <button
                          type="button"
                          onClick={() => setHorariosEscolhidos([])}
                          className="text-xs font-medium text-ink-secondary hover:text-ink underline-offset-4 hover:underline cursor-pointer rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                        >
                          Limpar tudo
                        </button>
                      )}
                    </div>

                    {qtdSelecionada === 0 ? (
                      <div className="rounded-xl border border-dashed border-line-strong/60 bg-surface-subtle/50 p-4 text-center space-y-1.5">
                        <p className="text-sm font-medium text-ink-secondary">Nenhum horário selecionado</p>
                        <p className="text-xs text-ink-muted leading-relaxed">
                          Clique em um ou mais horários na agenda ao lado para montar sua sessão ou pacote.
                        </p>
                      </div>
                    ) : (
                      <>
                        {/* Lista de horários escolhidos com botão remover >= 24x24px */}
                        <ul className="space-y-1.5 max-h-56 overflow-y-auto pr-1">
                          {horariosEscolhidos.map((h) => (
                            <li
                              key={h}
                              className="flex items-center justify-between gap-2 rounded-xl border border-line bg-surface-subtle/60 px-3 py-1.5 text-xs text-ink"
                            >
                              <span className="capitalize font-medium tabular-nums truncate">
                                {formatarHorarioChip(h)}
                              </span>
                              <button
                                type="button"
                                onClick={() => setHorariosEscolhidos((prev) => prev.filter((item) => item !== h))}
                                aria-label={`Remover horário ${formatarHorarioChip(h)}`}
                                className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-md text-ink-muted hover:bg-danger-soft hover:text-danger-text transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                              >
                                <X className="h-3.5 w-3.5" aria-hidden="true" />
                              </button>
                            </li>
                          ))}
                        </ul>

                        {/* Barra de progresso para desconto de pacote */}
                        {descontoConfigurado > 0 && elegivelDescontoPacote && (
                          <div className="rounded-xl bg-sage-soft/75 border border-sage-border p-3 space-y-2">
                            <div className="flex items-center justify-between gap-2 text-xs font-medium text-sage-text">
                              {faltamParaDesconto > 0 ? (
                                <span>
                                  Adicione +{faltamParaDesconto} {faltamParaDesconto === 1 ? "sessão" : "sessões"} para{" "}
                                  <strong>{formatarPercentual(descontoConfigurado)}% OFF</strong>
                                </span>
                              ) : (
                                <span className="inline-flex items-center gap-1 font-semibold">
                                  <Sparkles className="h-3.5 w-3.5" aria-hidden="true" />
                                  Desconto de {formatarPercentual(descontoConfigurado)}% ativado!
                                </span>
                              )}
                              <span className="tabular-nums font-semibold">
                                {Math.min(qtdSelecionada, qtdMinPacote)}/{qtdMinPacote}
                              </span>
                            </div>
                            <div className="h-1.5 w-full overflow-hidden rounded-full bg-surface">
                              <div
                                className="h-full rounded-full bg-sage transition-all duration-300"
                                style={{ width: `${progressoPacotePct}%` }}
                              />
                            </div>
                          </div>
                        )}

                        {descontoConfigurado > 0 && !elegivelDescontoPacote && qtdSelecionada > 1 && (
                          <p className="text-xs text-amber-text bg-amber-soft border border-amber-border rounded-xl px-3 py-2">
                            Sessões de {duracaoAtiva} min não aplicam desconto de pacote (válido a partir de {duracaoMinDesconto} min).
                          </p>
                        )}
                      </>
                    )}

                    {/* Totais (apenas autenticado) + CTA */}
                    <div className="pt-3 border-t border-line space-y-3" aria-live="polite">
                      {session && perfil && qtdSelecionada > 0 && (
                        <div className="space-y-1">
                          <p className="text-xs text-ink-muted tabular-nums">
                            {qtdSelecionada} × {duracaoAtiva} min ·{" "}
                            {aplicaDesconto ? (
                              <>
                                <span className="line-through">{formatarMoeda(valorUnitarioOriginal)}</span>{" "}
                                <strong className="text-sage-text">{formatarMoeda(valorUnitarioFinal)}</strong>/sessão
                              </>
                            ) : (
                              <>{formatarMoeda(valorUnitarioOriginal)}/sessão</>
                            )}
                          </p>
                          <div className="flex flex-wrap items-baseline gap-2">
                            {aplicaDesconto && (
                              <span className="text-sm line-through text-ink-muted tabular-nums">
                                {formatarMoeda(valorTotalOriginal)}
                              </span>
                            )}
                            <span className="font-serif text-2xl font-semibold text-ink tabular-nums">
                              {formatarMoeda(valorTotalFinal)}
                            </span>
                            {aplicaDesconto && (
                              <Badge variant="sage">
                                Economia de {formatarMoeda(economiaTotal)}
                              </Badge>
                            )}
                          </div>
                        </div>
                      )}

                      {session ? (
                        <Button
                          variant="sage"
                          size="lg"
                          className="w-full"
                          disabled={isLoading || qtdSelecionada === 0}
                          onClick={handleAgendar}
                        >
                          {isLoading ? (
                            <>
                              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                              {cartaoHabilitado ? "Reservando horário..." : "Gerando Pix..."}
                            </>
                          ) : qtdSelecionada <= 1 ? (
                            <>
                              {cartaoHabilitado ? "Continuar para pagamento" : "Confirmar e gerar Pix"}
                              <ArrowRight className="h-4 w-4" aria-hidden="true" />
                            </>
                          ) : (
                            <>
                              {cartaoHabilitado
                                ? `Ir para pagamento (${qtdSelecionada})`
                                : `Gerar Pix do pacote (${qtdSelecionada})`}
                              <ArrowRight className="h-4 w-4" aria-hidden="true" />
                            </>
                          )}
                        </Button>
                      ) : (
                        <div className="space-y-2">
                          <Button
                            variant="primary"
                            size="lg"
                            className="w-full"
                            onClick={iniciarLoginComRascunho}
                          >
                            {qtdSelecionada > 0
                              ? "Entrar com Google para ver valores"
                              : "Entrar com Google para agendar"}
                            <ArrowRight className="h-4 w-4" aria-hidden="true" />
                          </Button>
                          <p className="text-[11px] text-center text-ink-muted leading-relaxed">
                            {qtdSelecionada > 0
                              ? "Seus horários selecionados ficam salvos durante o login."
                              : "Valores e condições são exibidos de forma privada após entrar."}
                          </p>
                        </div>
                      )}
                    </div>
                  </aside>
                </div>
              )}
            </TabsContent>

            {session && (
              <TabsContent value="consultas" className="mt-5">
                <MinhasConsultas
                  idToken={session.idToken}
                  refreshKey={refreshConsultas}
                  onContagemProximas={setContagemProximas}
                  onIrParaAgendar={() => setAbaAtiva("agendar")}
                  onConsultaCancelada={() => {
                    setPixData(null);
                    setHorariosEscolhidos([]);
                    setRefreshConsultas((n) => n + 1);
                  }}
                />
              </TabsContent>
            )}
          </Tabs>
        )}
      </main>

      {/* Barra inferior compacta no mobile quando há horários selecionados */}
      {mostrarBarraMobile && (
        <div className="fixed inset-x-0 bottom-0 z-30 border-t border-line bg-surface/95 backdrop-blur-md px-4 py-3 shadow-lg lg:hidden">
          <div className="mx-auto flex max-w-xl items-center justify-between gap-3">
            <div className="min-w-0">
              <p className="text-xs font-medium text-ink-muted">
                {qtdSelecionada === 1 ? "1 sessão selecionada" : `${qtdSelecionada} sessões selecionadas`}
                {aplicaDesconto && ` · -${formatarPercentual(descontoAtivo)}%`}
              </p>
              <p className="font-serif text-lg font-semibold text-ink tabular-nums">
                {session && perfil ? formatarMoeda(valorTotalFinal) : `${duracaoAtiva} min cada`}
              </p>
            </div>
            {session ? (
              <Button variant="sage" size="md" disabled={isLoading} onClick={handleAgendar}>
                {isLoading ? (
                  <>
                    <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                    Gerando...
                  </>
                ) : (
                  <>
                    {cartaoHabilitado ? "Pagar" : "Gerar Pix"}
                    <ArrowRight className="h-4 w-4" aria-hidden="true" />
                  </>
                )}
              </Button>
            ) : (
              <Button variant="primary" size="md" onClick={iniciarLoginComRascunho}>
                Continuar
                <ArrowRight className="h-4 w-4" aria-hidden="true" />
              </Button>
            )}
          </div>
        </div>
      )}

      {/* Modal de confirmação para cancelar reserva Pix pendente */}
      <Dialog open={modalCancelarPixAberto} onOpenChange={(o) => !cancelandoPix && setModalCancelarPixAberto(o)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Cancelar esta reserva?</DialogTitle>
            <DialogDescription>
              {pixData && pixData.quantidadeSessoes > 1
                ? "Todas as sessões pendentes deste pacote serão liberadas e você voltará para a agenda para escolher novos horários."
                : "O horário reservado será liberado e você voltará para a agenda para escolher outro horário."}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="secondary" disabled={cancelandoPix} onClick={() => setModalCancelarPixAberto(false)}>
              Continuar pagando
            </Button>
            <Button variant="danger" disabled={cancelandoPix} onClick={cancelarReservaPix}>
              {cancelandoPix ? "Cancelando..." : "Sim, cancelar reserva"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <footer className="mt-12 border-t border-line bg-surface/60">
        <div className="mx-auto flex max-w-6xl flex-col sm:flex-row items-center justify-between gap-2 px-4 sm:px-6 py-5 text-xs text-ink-muted">
          <p>{perfilPsicologo?.nomeExibicao ?? "Consultório de Psicologia"}</p>
          <Link
            href="/privacidade"
            className="font-medium text-ink-secondary underline-offset-4 hover:underline hover:text-ink rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            Política de Privacidade (LGPD)
          </Link>
        </div>
      </footer>
    </div>
  );
}
