"use client";

import { useActionState, useState } from "react";
import { Loader2, Save, Sparkles } from "lucide-react";
import { type PrecoDuracaoDto } from "@/lib/admin";
import { formatarMoeda } from "@/lib/api";
import { salvarSessoes, type EstadoForm } from "./actions";
import Feedback from "./Feedback";
import { Button } from "@/components/ui/Button";
import { Badge } from "@/components/ui/Badge";
import { Input, Label, Select } from "@/components/ui/Input";
import { cn } from "@/lib/cn";

type Props = {
  valorSessaoPadrao: number;
  valorSessaoSocialPadrao: number;
  duracoesPermitidas: number[];
  duracaoPadraoMinutos: number;
  quantidadeMinimaPacote: number;
  descontoPacotePercentual: number;
  precosDuracao: PrecoDuracaoDto[];
  duracoesDisponiveis: number[];
  valorMinimo: number;
  valorMaximo: number;
  quantidadeMinimaPacoteMin: number;
  quantidadeMinimaPacoteMax: number;
  descontoPacoteMaximo: number;
  duracaoMinimaDescontoPacote: number;
};

type CampoPreco = { valorPadrao: string; valorSocial: string };

const paraCampo = (valor: number) => valor.toFixed(2).replace(".", ",");
const paraPercentual = (valor: number) =>
  Number.isInteger(valor) ? String(valor) : valor.toString().replace(".", ",");

const lerNumero = (texto: string) => {
  const limpo = texto.replace(/[R$%\s]/g, "");
  return Number(limpo.includes(",") ? limpo.replace(/\./g, "").replace(",", ".") : limpo);
};

export default function FormSessoes(props: Props) {
  const [estado, acao, salvando] = useActionState<EstadoForm, FormData>(salvarSessoes, null);
  const [duracoes, setDuracoes] = useState<number[]>(props.duracoesPermitidas);
  const [duracaoPadrao, setDuracaoPadrao] = useState(props.duracaoPadraoMinutos);
  const [qtdMinPacote, setQtdMinPacote] = useState(props.quantidadeMinimaPacote);
  const [descontoTxt, setDescontoTxt] = useState(paraPercentual(props.descontoPacotePercentual));

  const [precos, setPrecos] = useState<Record<number, CampoPreco>>(() => {
    const mapa: Record<number, CampoPreco> = {};
    for (const item of props.precosDuracao) {
      mapa[item.duracaoMinutos] = {
        valorPadrao: paraCampo(item.valorPadrao),
        valorSocial: paraCampo(item.valorSocial),
      };
    }
    for (const d of props.duracoesPermitidas) {
      if (!mapa[d]) {
        mapa[d] = {
          valorPadrao: paraCampo(props.valorSessaoPadrao),
          valorSocial: paraCampo(props.valorSessaoSocialPadrao),
        };
      }
    }
    return mapa;
  });

  const alternar = (d: number, marcado: boolean) => {
    const novas = marcado ? [...duracoes, d].sort((a, b) => a - b) : duracoes.filter((x) => x !== d);
    setDuracoes(novas);
    if (marcado && !precos[d]) {
      const base = precos[duracaoPadrao] ?? {
        valorPadrao: paraCampo(props.valorSessaoPadrao),
        valorSocial: paraCampo(props.valorSessaoSocialPadrao),
      };
      setPrecos((prev) => ({ ...prev, [d]: { ...base } }));
    }
    if (!novas.includes(duracaoPadrao) && novas.length > 0) setDuracaoPadrao(novas[0]);
  };

  const atualizarPreco = (d: number, campo: keyof CampoPreco, valor: string) => {
    setPrecos((prev) => ({
      ...prev,
      [d]: {
        valorPadrao: prev[d]?.valorPadrao ?? paraCampo(props.valorSessaoPadrao),
        valorSocial: prev[d]?.valorSocial ?? paraCampo(props.valorSessaoSocialPadrao),
        [campo]: valor,
      },
    }));
  };

  const duracaoSimulacao =
    duracaoPadrao >= props.duracaoMinimaDescontoPacote
      ? duracaoPadrao
      : duracoes.find((d) => d >= props.duracaoMinimaDescontoPacote) ?? null;

  const valorBasePreview = duracaoSimulacao ? lerNumero(precos[duracaoSimulacao]?.valorPadrao ?? "") : NaN;
  const valorSocialPreview = duracaoSimulacao ? lerNumero(precos[duracaoSimulacao]?.valorSocial ?? "") : NaN;
  const descontoPreview = lerNumero(descontoTxt);
  const previewValido =
    duracaoSimulacao !== null &&
    Number.isFinite(valorBasePreview) &&
    valorBasePreview > 0 &&
    Number.isFinite(descontoPreview) &&
    descontoPreview > 0 &&
    descontoPreview <= props.descontoPacoteMaximo;
  const valorUnitarioPreview = previewValido
    ? Math.max(0.01, Math.round(valorBasePreview * (1 - descontoPreview / 100) * 100) / 100)
    : 0;
  const previewSocialValido = previewValido && Number.isFinite(valorSocialPreview) && valorSocialPreview > 0;
  const valorUnitarioSocialPreview = previewSocialValido
    ? Math.max(0.01, Math.round(valorSocialPreview * (1 - descontoPreview / 100) * 100) / 100)
    : 0;

  return (
    <form action={acao} className="space-y-6">
      <fieldset>
        <legend className="block text-sm font-medium text-ink mb-1">Durações oferecidas aos pacientes</legend>
        <p className="text-xs text-ink-muted mb-3">
          Quando mais de uma duração estiver marcada, o paciente escolhe o tempo do atendimento ao agendar.
        </p>
        <div className="flex flex-wrap gap-2">
          {props.duracoesDisponiveis.map((d) => {
            const marcado = duracoes.includes(d);
            return (
              <label
                key={d}
                className={cn(
                  "inline-flex items-center gap-2 px-3.5 py-2 rounded-xl border cursor-pointer text-sm font-medium transition-colors",
                  "has-[:focus-visible]:ring-2 has-[:focus-visible]:ring-focus-ring",
                  marcado ? "border-brand bg-brand-soft/80 text-ink" : "border-line bg-surface-subtle/50 text-ink-secondary"
                )}
              >
                <input
                  type="checkbox"
                  name="duracoesPermitidas"
                  value={d}
                  checked={marcado}
                  onChange={(e) => alternar(d, e.target.checked)}
                  className="h-4 w-4 accent-brand"
                />
                <span className="tabular-nums">{d} min</span>
              </label>
            );
          })}
        </div>
        {duracoes.length === 0 && (
          <p role="alert" className="text-sm mt-2 font-medium text-danger-text">
            Marque pelo menos uma duração.
          </p>
        )}
      </fieldset>

      {duracoes.length > 0 && (
        <div className="space-y-3">
          <div>
            <h3 className="text-sm font-semibold text-ink">Valores por duração (R$)</h3>
            <p id="valores-ajuda" className="text-xs text-ink-muted mt-0.5 leading-relaxed">
              Entre {formatarMoeda(props.valorMinimo)} e {formatarMoeda(props.valorMaximo)}. Para a duração padrão do
              paciente continua valendo o valor individual configurado em Pacientes; para outras durações vale esta tabela.
            </p>
          </div>

          <div className="space-y-2.5">
            {duracoes.map((d) => {
              const campo = precos[d] ?? {
                valorPadrao: paraCampo(props.valorSessaoPadrao),
                valorSocial: paraCampo(props.valorSessaoSocialPadrao),
              };
              const semDesconto = d < props.duracaoMinimaDescontoPacote;

              return (
                <div
                  key={d}
                  className="grid grid-cols-1 sm:grid-cols-[155px_1fr_1fr] gap-3 items-center p-4 rounded-xl bg-surface-subtle/60 border border-line"
                >
                  <div className="space-y-1.5">
                    <span className="font-semibold text-sm text-ink tabular-nums">{d} minutos</span>
                    <div className="flex flex-wrap gap-1">
                      {d === duracaoPadrao && <Badge variant="brand">Padrão</Badge>}
                      {semDesconto && <Badge variant="amber">Sem desc. pacote</Badge>}
                    </div>
                  </div>

                  <div>
                    <Label htmlFor={`precoPadrao_${d}`} className="text-xs text-ink-muted">
                      Valor Padrão (R$)
                    </Label>
                    <Input
                      id={`precoPadrao_${d}`}
                      name={`precoPadrao_${d}`}
                      inputMode="decimal"
                      required
                      value={campo.valorPadrao}
                      onChange={(e) => atualizarPreco(d, "valorPadrao", e.target.value)}
                      aria-describedby="valores-ajuda"
                      className="tabular-nums"
                    />
                  </div>

                  <div>
                    <Label htmlFor={`precoSocial_${d}`} className="text-xs text-ink-muted">
                      Valor Social (R$)
                    </Label>
                    <Input
                      id={`precoSocial_${d}`}
                      name={`precoSocial_${d}`}
                      inputMode="decimal"
                      required
                      value={campo.valorSocial}
                      onChange={(e) => atualizarPreco(d, "valorSocial", e.target.value)}
                      aria-describedby="valores-ajuda"
                      className="tabular-nums"
                    />
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      )}

      <div className="max-w-xs">
        <Label htmlFor="duracaoPadraoMinutos">Duração padrão (novos pacientes)</Label>
        <Select
          id="duracaoPadraoMinutos"
          name="duracaoPadraoMinutos"
          value={duracaoPadrao}
          onChange={(e) => setDuracaoPadrao(Number(e.target.value))}
        >
          {duracoes.map((d) => (
            <option key={d} value={d}>
              {d} minutos
            </option>
          ))}
        </Select>
      </div>

      {/* Desconto por pacote */}
      <div className="p-5 rounded-2xl bg-surface-subtle/60 border border-line space-y-4">
        <div className="space-y-1">
          <h3 className="font-serif text-lg font-semibold text-ink flex items-center gap-2">
            <Sparkles className="h-4 w-4 text-sage-text" aria-hidden="true" />
            Desconto para pacote de sessões
          </h3>
          <p className="text-xs text-ink-muted leading-relaxed">
            Aplicado para atendimentos <strong>Padrão e Social</strong> em múltiplos horários pagos em um único Pix.
            Válido apenas para durações de <strong>{props.duracaoMinimaDescontoPacote} min ou mais</strong>. Deixe em{" "}
            <strong>0%</strong> para desativar.
          </p>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
          <div>
            <Label htmlFor="quantidadeMinimaPacote">A partir de quantas sessões</Label>
            <Input
              id="quantidadeMinimaPacote"
              name="quantidadeMinimaPacote"
              type="number"
              min={props.quantidadeMinimaPacoteMin}
              max={props.quantidadeMinimaPacoteMax}
              required
              value={qtdMinPacote}
              onChange={(e) => setQtdMinPacote(Number(e.target.value))}
              className="tabular-nums"
            />
            <p className="text-xs text-ink-muted mt-1.5">
              Entre {props.quantidadeMinimaPacoteMin} e {props.quantidadeMinimaPacoteMax} sessões.
            </p>
          </div>

          <div>
            <Label htmlFor="descontoPacotePercentual">Desconto do pacote (%)</Label>
            <Input
              id="descontoPacotePercentual"
              name="descontoPacotePercentual"
              inputMode="decimal"
              required
              value={descontoTxt}
              onChange={(e) => setDescontoTxt(e.target.value)}
              placeholder="0"
              className="tabular-nums"
            />
            <p className="text-xs text-ink-muted mt-1.5">
              De 0% (desativado) até {props.descontoPacoteMaximo}%.
            </p>
          </div>
        </div>

        {previewValido ? (
          <div className="rounded-xl bg-sage-soft border border-sage-border p-3.5 space-y-1 text-xs font-medium text-sage-text tabular-nums">
            <p>
              Simulação Padrão ({qtdMinPacote}× {duracaoSimulacao} min): {formatarMoeda(valorBasePreview)} →{" "}
              <strong>{formatarMoeda(valorUnitarioPreview)}</strong>/sessão · Total:{" "}
              <strong>{formatarMoeda(valorUnitarioPreview * qtdMinPacote)}</strong> (economia de{" "}
              {formatarMoeda((valorBasePreview - valorUnitarioPreview) * qtdMinPacote)})
            </p>
            {previewSocialValido && (
              <p>
                Simulação Social ({qtdMinPacote}× {duracaoSimulacao} min): {formatarMoeda(valorSocialPreview)} →{" "}
                <strong>{formatarMoeda(valorUnitarioSocialPreview)}</strong>/sessão · Total:{" "}
                <strong>{formatarMoeda(valorUnitarioSocialPreview * qtdMinPacote)}</strong> (economia de{" "}
                {formatarMoeda((valorSocialPreview - valorUnitarioSocialPreview) * qtdMinPacote)})
              </p>
            )}
          </div>
        ) : (
          <p className="text-xs text-ink-muted">
            {descontoPreview > 0 && duracaoSimulacao === null
              ? `Nenhuma duração de ${props.duracaoMinimaDescontoPacote} min ou mais está marcada — o desconto de pacote só se aplica a partir de ${props.duracaoMinimaDescontoPacote} min.`
              : "Desconto de pacote desativado (pacientes ainda podem selecionar vários horários sem desconto)."}
          </p>
        )}
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" disabled={salvando || duracoes.length === 0}>
          {salvando ? (
            <>
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Salvando...
            </>
          ) : (
            <>
              <Save className="h-4 w-4" aria-hidden="true" />
              Salvar sessões e valores
            </>
          )}
        </Button>
        <Feedback estado={estado} />
      </div>
    </form>
  );
}
