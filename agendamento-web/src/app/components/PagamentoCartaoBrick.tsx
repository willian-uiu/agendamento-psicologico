"use client";

import { useEffect, useId, useRef, useState } from "react";
import { useTheme } from "next-themes";
import { AlertCircle, CreditCard, Info } from "lucide-react";
import { toast } from "sonner";
import { API_URL, MERCADOPAGO_PUBLIC_KEY } from "@/lib/api";
import { Alert } from "@/components/ui/Alert";
import { Skeleton } from "@/components/ui/Skeleton";

type CardFormData = {
  token: string;
  payment_method_id: string;
  installments: number | string;
  issuer_id?: string | number | null;
  payer?: {
    email?: string;
    identification?: {
      type?: string;
      number?: string;
    };
  };
};

type BrickController = {
  unmount: () => Promise<void> | void;
};

type MercadoPagoInstance = {
  bricks: () => {
    create: (brick: "cardPayment", containerId: string, settings: Record<string, unknown>) => Promise<BrickController>;
  };
};

declare global {
  interface Window {
    MercadoPago?: new (publicKey: string, options?: { locale?: string }) => MercadoPagoInstance;
  }
}

const MP_SDK_URL = "https://sdk.mercadopago.com/js/v2";
let sdkPromise: Promise<void> | null = null;

function carregarSdkMercadoPago(): Promise<void> {
  if (typeof window === "undefined") return Promise.reject(new Error("Ambiente sem navegador."));
  if (window.MercadoPago) return Promise.resolve();
  if (sdkPromise) return sdkPromise;

  sdkPromise = new Promise<void>((resolve, reject) => {
    const existente = document.querySelector<HTMLScriptElement>(`script[src="${MP_SDK_URL}"]`);
    if (existente) {
      existente.addEventListener("load", () => resolve(), { once: true });
      existente.addEventListener("error", () => {
        sdkPromise = null;
        reject(new Error("Falha ao carregar o SDK do Mercado Pago."));
      }, { once: true });
      return;
    }

    const script = document.createElement("script");
    script.src = MP_SDK_URL;
    script.async = true;
    script.onload = () => resolve();
    script.onerror = () => {
      sdkPromise = null;
      reject(new Error("Falha ao carregar o formulário seguro de cartão."));
    };
    document.head.appendChild(script);
  });

  return sdkPromise;
}

type Props = {
  tipo: "consulta" | "pacote";
  referenciaId: string;
  valorTotal: number;
  emailInicial?: string | null;
  idToken?: string;
  onAprovado: (parcelas: number, aguardandoRemarcacao: boolean) => void;
  onEmAnalise: (mensagem: string) => void;
  onSessaoExpirada: () => void;
};

export default function PagamentoCartaoBrick({
  tipo,
  referenciaId,
  valorTotal,
  emailInicial,
  idToken,
  onAprovado,
  onEmAnalise,
  onSessaoExpirada,
}: Props) {
  const { resolvedTheme } = useTheme();
  const ehEscuro = resolvedTheme === "dark";
  const rawId = useId();
  const containerId = `mp-card-brick-${rawId.replace(/[^a-zA-Z0-9_-]/g, "")}`;

  const [pronto, setPronto] = useState(false);
  const [erroCarga, setErroCarga] = useState<string | null>(() =>
    MERCADOPAGO_PUBLIC_KEY ? null : "Pagamento com cartão indisponível no momento. Utilize o Pix."
  );
  const [erroPagamento, setErroPagamento] = useState<string | null>(null);

  const callbacksRef = useRef({ onAprovado, onEmAnalise, onSessaoExpirada, idToken });
  useEffect(() => {
    callbacksRef.current = { onAprovado, onEmAnalise, onSessaoExpirada, idToken };
  }, [onAprovado, onEmAnalise, onSessaoExpirada, idToken]);

  useEffect(() => {
    if (!MERCADOPAGO_PUBLIC_KEY) {
      return;
    }

    let cancelado = false;
    let controller: BrickController | null = null;

    const montarBrick = async () => {
      try {
        await carregarSdkMercadoPago();
        if (cancelado || !window.MercadoPago) return;
        setPronto(false);
        setErroCarga(null);

        const container = document.getElementById(containerId);
        if (!container) return;
        container.innerHTML = "";

        const mp = new window.MercadoPago(MERCADOPAGO_PUBLIC_KEY, { locale: "pt-BR" });
        const bricksBuilder = mp.bricks();

        const settings: Record<string, unknown> = {
          initialization: {
            amount: Number(valorTotal.toFixed(2)),
            ...(emailInicial ? { payer: { email: emailInicial } } : {}),
          },
          customization: {
            visual: {
              hideFormTitle: true,
              style: {
                theme: ehEscuro ? "dark" : "default",
                customVariables: ehEscuro
                  ? {
                      textPrimaryColor: "#f1f5f9",
                      textSecondaryColor: "#94a3b8",
                      inputBackgroundColor: "#1e293b",
                      formBackgroundColor: "#162033",
                      baseColor: "#6ee7b7",
                      baseColorFirstVariant: "#a7f3d0",
                      baseColorSecondVariant: "#34d399",
                      errorColor: "#fda4af",
                      outlinePrimaryColor: "#475569",
                      outlineSecondaryColor: "#2e3c51",
                      buttonTextColor: "#0b241b",
                      borderRadiusMedium: "12px",
                      borderRadiusLarge: "16px",
                    }
                  : {
                      textPrimaryColor: "#0f172a",
                      textSecondaryColor: "#475569",
                      inputBackgroundColor: "#ffffff",
                      formBackgroundColor: "#ffffff",
                      baseColor: "#1f5c45",
                      baseColorFirstVariant: "#174735",
                      baseColorSecondVariant: "#12382a",
                      errorColor: "#b4232c",
                      outlinePrimaryColor: "#94a3b8",
                      outlineSecondaryColor: "#cbd5e1",
                      buttonTextColor: "#ffffff",
                      borderRadiusMedium: "12px",
                      borderRadiusLarge: "16px",
                    },
              },
              texts: {
                formSubmit: "Pagar com cartão",
              },
            },
            paymentMethods: {
              types: {
                excluded: ["debit_card", "prepaid_card"],
              },
              minInstallments: 1,
              maxInstallments: 12,
            },
          },
          callbacks: {
            onReady: () => {
              if (!cancelado) setPronto(true);
            },
            onError: (erro: unknown) => {
              console.error("Erro no Card Payment Brick:", erro);
              if (!cancelado) {
                setPronto(true);
                setErroPagamento("Não foi possível validar os dados do cartão. Verifique os campos e tente novamente.");
              }
            },
            onSubmit: async (cardFormData: CardFormData) => {
              setErroPagamento(null);
              const { idToken: tokenAtual, onAprovado: aoAprovar, onEmAnalise: aoAnalisar, onSessaoExpirada: aoExpirar } =
                callbacksRef.current;

              const parcelas = Number(cardFormData.installments) || 1;
              const payload = {
                ...(tipo === "pacote" ? { pacoteId: referenciaId } : { consultaId: referenciaId }),
                tokenCartao: cardFormData.token,
                paymentMethodId: cardFormData.payment_method_id,
                parcelas,
                issuerId: cardFormData.issuer_id != null ? String(cardFormData.issuer_id) : null,
                emailPagador: cardFormData.payer?.email ?? emailInicial ?? null,
                cpfPagador: cardFormData.payer?.identification?.number ?? null,
              };

              const res = await fetch(`${API_URL}/api/Pagamentos/cartao`, {
                method: "POST",
                headers: {
                  "Content-Type": "application/json",
                  Authorization: `Bearer ${tokenAtual ?? ""}`,
                },
                body: JSON.stringify(payload),
              });

              if (res.status === 401) {
                aoExpirar();
                const msg = "Sua sessão expirou. Entre novamente para concluir o pagamento.";
                setErroPagamento(msg);
                toast.error("Sessão expirada", { description: msg });
                throw new Error(msg);
              }

              const dados = (await res.json().catch(() => null)) as {
                aprovado?: boolean;
                status?: string;
                resultadoConfirmacao?: string;
                parcelas?: number;
                mensagem?: string;
                erro?: string;
                detail?: string;
              } | null;

              if (res.ok && dados?.status === "aprovado") {
                toast.success("Pagamento aprovado!", {
                  description: dados.mensagem ?? "Sua consulta está confirmada.",
                });
                aoAprovar(
                  dados.parcelas ?? parcelas,
                  dados.resultadoConfirmacao === "AguardandoRemarcacao"
                );
                return;
              }

              if (res.status === 202 || dados?.status === "em_analise") {
                const msg =
                  dados?.mensagem ??
                  "Seu pagamento está em análise pela operadora do cartão. Avisaremos por e-mail assim que for aprovado.";
                toast.info("Pagamento em análise", { description: msg });
                aoAnalisar(msg);
                return;
              }

              const mensagemErro =
                dados?.mensagem ||
                dados?.erro ||
                dados?.detail ||
                "Pagamento não autorizado. Tente outro cartão ou conclua via Pix.";
              setErroPagamento(mensagemErro);
              toast.error("Pagamento não concluído", { description: mensagemErro });
              throw new Error(mensagemErro);
            },
          },
        };

        const criado = await bricksBuilder.create("cardPayment", containerId, settings);
        if (cancelado) {
          await criado.unmount();
          return;
        }
        controller = criado;
      } catch (err) {
        console.error("Falha ao inicializar Card Payment Brick:", err);
        if (!cancelado) {
          setErroCarga("Não foi possível carregar o formulário de cartão. Você pode pagar via Pix normalmente.");
        }
      }
    };

    montarBrick();

    return () => {
      cancelado = true;
      if (controller) {
        Promise.resolve(controller.unmount()).catch(() => {});
      }
    };
  }, [containerId, valorTotal, emailInicial, ehEscuro, tipo, referenciaId]);

  if (erroCarga) {
    return (
      <Alert variant="amber" title="Cartão indisponível no momento">
        <div className="flex items-start gap-2">
          <AlertCircle className="h-4 w-4 shrink-0 mt-0.5" aria-hidden="true" />
          <p>{erroCarga}</p>
        </div>
      </Alert>
    );
  }

  return (
    <div className="space-y-4">
      <div className="rounded-xl border border-line bg-surface-subtle/60 px-3.5 py-2.5 text-xs text-ink-muted flex items-start gap-2 leading-relaxed">
        <Info className="h-4 w-4 shrink-0 text-ink-secondary mt-0.5" aria-hidden="true" />
        <p>
          Parcelamento em até <strong className="font-semibold text-ink">12×</strong> no cartão de crédito. Eventuais
          juros de parcelamento são calculados e exibidos pelo Mercado Pago antes da confirmação.
        </p>
      </div>

      {erroPagamento && (
        <Alert variant="danger" title="Não foi possível aprovar o cartão">
          <p>{erroPagamento}</p>
          <p className="mt-1 text-xs opacity-90">
            Sua reserva continua garantida enquanto o contador estiver ativo. Você pode tentar outro cartão ou trocar
            para a aba Pix.
          </p>
        </Alert>
      )}

      {!pronto && (
        <div className="space-y-3 py-2" aria-busy="true" aria-label="Carregando formulário de cartão de crédito">
          <div className="flex items-center gap-2 text-xs text-ink-muted">
            <CreditCard className="h-4 w-4" aria-hidden="true" />
            <span>Carregando ambiente seguro do Mercado Pago...</span>
          </div>
          <Skeleton className="h-11 w-full rounded-xl" />
          <div className="grid grid-cols-2 gap-3">
            <Skeleton className="h-11 w-full rounded-xl" />
            <Skeleton className="h-11 w-full rounded-xl" />
          </div>
          <Skeleton className="h-11 w-full rounded-xl" />
          <Skeleton className="h-12 w-full rounded-xl" />
        </div>
      )}

      <div id={containerId} className={!pronto ? "sr-only" : undefined} />
    </div>
  );
}
