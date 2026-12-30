"use client";

import { useActionState, useState } from "react";
import { RotateCcw, Wallet } from "lucide-react";
import { toast } from "sonner";
import {
  confirmarPagamentoManualAdmin,
  estornarConsultaPassadaAdmin,
  reverterPagamentoManualAdmin,
  type EstadoForm,
} from "../actions";
import { formatarDataHora, formatarMoeda } from "@/lib/api";
import { Button } from "@/components/ui/Button";
import { Input, Label, Select, Textarea } from "@/components/ui/Input";
import { Alert } from "@/components/ui/Alert";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/Dialog";

type ConsultaItem = {
  id: string;
  dataHora: string;
  duracaoMinutos: number;
  valor: number;
  status: string;
  pacoteId: string | null;
  podeConfirmarPagamentoManual: boolean;
  podeReverterPagamentoManual: boolean;
  podeEstornarPassada: boolean;
};

type Props = {
  pacienteId: string;
  consulta: ConsultaItem;
  qtdPendentesNoPacote: number;
};

function dataHojeSaoPaulo(): string {
  const partes = new Intl.DateTimeFormat("en-CA", {
    timeZone: "America/Sao_Paulo",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).formatToParts(new Date());
  const ano = partes.find((p) => p.type === "year")?.value ?? "2026";
  const mes = partes.find((p) => p.type === "month")?.value ?? "01";
  const dia = partes.find((p) => p.type === "day")?.value ?? "01";
  return `${ano}-${mes}-${dia}`;
}

export default function ModalStatusPagamento({ pacienteId, consulta, qtdPendentesNoPacote }: Props) {
  const [aberto, setAberto] = useState(false);
  const [aplicarAoPacote, setAplicarAoPacote] = useState(true);
  const [dataPagamento] = useState(() => dataHojeSaoPaulo());
  const [referenciaAgora] = useState(() => Date.now());

  const modo: "confirmar" | "reverter" | "estornar" | null = consulta.podeConfirmarPagamentoManual
    ? "confirmar"
    : consulta.podeReverterPagamentoManual
      ? "reverter"
      : consulta.podeEstornarPassada
        ? "estornar"
        : null;

  const ehFutura = new Date(consulta.dataHora).getTime() > referenciaAgora;
  const mostrarOpcaoPacote = modo === "confirmar" && Boolean(consulta.pacoteId) && qtdPendentesNoPacote > 1;

  const notificarResultado = (res: EstadoForm) => {
    if (!res) return res;
    if (res.ok) {
      toast.success("Status atualizado", { description: res.mensagem });
      setAberto(false);
    } else {
      toast.error("Não foi possível atualizar", { description: res.mensagem });
    }
    return res;
  };

  const [estadoConfirmar, acaoConfirmar, enviandoConfirmar] = useActionState<EstadoForm, FormData>(
    async (estadoAnterior, formData) =>
      notificarResultado(await confirmarPagamentoManualAdmin(pacienteId, consulta.id, estadoAnterior, formData)),
    null
  );
  const [estadoReverter, acaoReverter, enviandoReverter] = useActionState<EstadoForm, FormData>(
    async (estadoAnterior, formData) =>
      notificarResultado(await reverterPagamentoManualAdmin(pacienteId, consulta.id, estadoAnterior, formData)),
    null
  );
  const [estadoEstornar, acaoEstornar, enviandoEstornar] = useActionState<EstadoForm, FormData>(
    async (estadoAnterior, formData) =>
      notificarResultado(await estornarConsultaPassadaAdmin(pacienteId, consulta.id, estadoAnterior, formData)),
    null
  );

  const enviando = enviandoConfirmar || enviandoReverter || enviandoEstornar;

  if (!modo) return null;

  const resumoData = formatarDataHora(consulta.dataHora);
  const tituloBotao =
    modo === "confirmar"
      ? "Confirmar pagamento"
      : modo === "reverter"
        ? "Reverter pagamento"
        : "Estornar";

  return (
    <>
      <Button
        variant={modo === "confirmar" ? "sage" : "secondary"}
        size="sm"
        onClick={() => setAberto(true)}
      >
        {modo === "confirmar" ? (
          <Wallet className="h-3.5 w-3.5" aria-hidden="true" />
        ) : (
          <RotateCcw className="h-3.5 w-3.5" aria-hidden="true" />
        )}
        {tituloBotao}
      </Button>

      <Dialog open={aberto} onOpenChange={(o) => !enviando && setAberto(o)}>
        <DialogContent className="max-w-lg max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {modo === "confirmar"
                ? "Confirmar pagamento manualmente"
                : modo === "reverter"
                  ? "Reverter pagamento para pendente"
                  : "Estornar consulta passada"}
            </DialogTitle>
            <DialogDescription>
              {modo === "confirmar"
                ? "Registre um recebimento feito fora do checkout automático. O valor passará a compor o Faturamento e o Receita Saúde."
                : modo === "reverter"
                  ? "A consulta voltará a aguardar pagamento com prazo renovado por 24 horas e será removida do faturamento."
                  : "A consulta será marcada como cancelada e removida do Faturamento e do relatório do Receita Saúde."}
            </DialogDescription>
          </DialogHeader>

          <div className="mt-4 rounded-xl border border-line bg-surface-subtle px-3.5 py-2.5 text-sm text-ink tabular-nums">
            <p className="font-semibold">{resumoData}</p>
            <p className="text-xs text-ink-muted mt-0.5">
              {consulta.duracaoMinutos} min · {formatarMoeda(consulta.valor)}
            </p>
          </div>

          {modo === "confirmar" && (
            <form action={acaoConfirmar} className="mt-4 space-y-4">
              <input type="hidden" name="aplicarAoPacote" value={mostrarOpcaoPacote && aplicarAoPacote ? "true" : "false"} />

              <div>
                <Label htmlFor={`forma-pagamento-${consulta.id}`}>Forma de pagamento recebida</Label>
                <Select id={`forma-pagamento-${consulta.id}`} name="formaPagamento" defaultValue="PixManual" required>
                  <option value="PixManual">Pix (manual / direto na conta)</option>
                  <option value="CartaoManual">Cartão (maquininha / link externo)</option>
                  <option value="DinheiroTransferencia">Dinheiro ou transferência bancária</option>
                  <option value="OutroManual">Outro meio manual</option>
                </Select>
              </div>

              <div>
                <Label htmlFor={`data-pagamento-${consulta.id}`}>Data do recebimento (Receita Saúde)</Label>
                <Input
                  id={`data-pagamento-${consulta.id}`}
                  name="dataPagamento"
                  type="date"
                  defaultValue={dataPagamento}
                  required
                />
                <p className="text-xs text-ink-muted mt-1">
                  Usada no relatório fiscal de faturamento. Altere se o pagamento ocorreu em outro dia.
                </p>
              </div>

              {mostrarOpcaoPacote && (
                <fieldset className="rounded-xl border border-line bg-surface-subtle/60 p-3.5 space-y-2">
                  <legend className="text-xs font-semibold uppercase tracking-wide text-ink-muted px-1">
                    Sessão vinculada a um pacote
                  </legend>
                  <label className="flex items-start gap-2.5 text-sm text-ink cursor-pointer">
                    <input
                      type="radio"
                      name="escopoPacoteVisual"
                      checked={aplicarAoPacote}
                      onChange={() => setAplicarAoPacote(true)}
                      className="mt-1 h-4 w-4 accent-brand"
                    />
                    <span>
                      Confirmar todas as <strong>{qtdPendentesNoPacote} sessões pendentes</strong> deste pacote
                    </span>
                  </label>
                  <label className="flex items-start gap-2.5 text-sm text-ink cursor-pointer">
                    <input
                      type="radio"
                      name="escopoPacoteVisual"
                      checked={!aplicarAoPacote}
                      onChange={() => setAplicarAoPacote(false)}
                      className="mt-1 h-4 w-4 accent-brand"
                    />
                    <span>Confirmar apenas esta sessão</span>
                  </label>
                </fieldset>
              )}

              {ehFutura ? (
                <label className="flex items-start gap-2.5 rounded-xl border border-line bg-surface-subtle/50 p-3 text-sm text-ink cursor-pointer">
                  <input
                    type="checkbox"
                    name="notificarEAgenda"
                    defaultChecked
                    className="mt-0.5 h-4 w-4 rounded accent-brand"
                  />
                  <span>
                    Criar evento no Google Agenda e enviar e-mail de confirmação ao paciente
                  </span>
                </label>
              ) : (
                <Alert variant="info">
                  Sessão já realizada: o pagamento será registrado para Faturamento e Receita Saúde sem criar novo
                  evento na agenda ou enviar e-mail retroativo.
                </Alert>
              )}

              <div>
                <Label htmlFor={`obs-pagamento-${consulta.id}`}>Observação (opcional)</Label>
                <Textarea
                  id={`obs-pagamento-${consulta.id}`}
                  name="observacao"
                  rows={2}
                  maxLength={500}
                  placeholder="Ex.: Comprovante enviado no WhatsApp..."
                />
              </div>

              {estadoConfirmar && !estadoConfirmar.ok && <Alert variant="danger">{estadoConfirmar.mensagem}</Alert>}

              <DialogFooter>
                <Button variant="secondary" disabled={enviando} onClick={() => setAberto(false)}>
                  Voltar
                </Button>
                <Button type="submit" variant="sage" disabled={enviando}>
                  {enviando ? "Confirmando..." : "Confirmar pagamento"}
                </Button>
              </DialogFooter>
            </form>
          )}

          {modo === "reverter" && (
            <form action={acaoReverter} className="mt-4 space-y-4">
              <Alert variant="amber">
                Esta ação remove o evento do Google Agenda, limpa a data de pagamento (retirando do Faturamento e do
                Receita Saúde) e dá <strong>+24 horas</strong> de prazo antes da expiração automática.
              </Alert>

              <div>
                <Label htmlFor={`motivo-reverter-${consulta.id}`}>Motivo da reversão (obrigatório)</Label>
                <Textarea
                  id={`motivo-reverter-${consulta.id}`}
                  name="motivo"
                  rows={3}
                  maxLength={500}
                  required
                  placeholder="Ex.: Pagamento confirmado na consulta errada ou aguardando estorno..."
                />
              </div>

              {estadoReverter && !estadoReverter.ok && <Alert variant="danger">{estadoReverter.mensagem}</Alert>}

              <DialogFooter>
                <Button variant="secondary" disabled={enviando} onClick={() => setAberto(false)}>
                  Voltar
                </Button>
                <Button type="submit" variant="danger" disabled={enviando}>
                  {enviando ? "Revertendo..." : "Reverter para pendente"}
                </Button>
              </DialogFooter>
            </form>
          )}

          {modo === "estornar" && (
            <form action={acaoEstornar} className="mt-4 space-y-4">
              <Alert variant="danger">
                A consulta passada será marcada como <strong>Cancelada</strong> e removida do Faturamento e do
                relatório do Receita Saúde.
              </Alert>

              <div>
                <Label htmlFor={`motivo-estornar-${consulta.id}`}>Motivo do estorno (obrigatório)</Label>
                <Textarea
                  id={`motivo-estornar-${consulta.id}`}
                  name="motivo"
                  rows={3}
                  maxLength={500}
                  required
                  placeholder="Ex.: Sessão estornada integralmente ao paciente..."
                />
              </div>

              {estadoEstornar && !estadoEstornar.ok && <Alert variant="danger">{estadoEstornar.mensagem}</Alert>}

              <DialogFooter>
                <Button variant="secondary" disabled={enviando} onClick={() => setAberto(false)}>
                  Voltar
                </Button>
                <Button type="submit" variant="danger" disabled={enviando}>
                  {enviando ? "Estornando..." : "Confirmar estorno"}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
    </>
  );
}
