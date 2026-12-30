"use client";

import { useActionState, useEffect, useState } from "react";
import { Loader2, Save } from "lucide-react";
import { toast } from "sonner";
import type { Opcoes } from "@/lib/admin";
import { formatarMoeda } from "@/lib/api";
import { salvarCondicoes, type EstadoForm } from "../actions";
import { Button } from "@/components/ui/Button";
import { Input, Label, Select } from "@/components/ui/Input";
import { Alert } from "@/components/ui/Alert";
import { cn } from "@/lib/cn";

type Props = {
  pacienteId: string;
  tipo: "Padrao" | "Social";
  valorSessao: number;
  duracaoMinutos: number;
  ativo: boolean;
  opcoes: Opcoes;
};

const paraCampo = (valor: number) => valor.toFixed(2).replace(".", ",");

export default function FormCondicoes({ pacienteId, tipo, valorSessao, duracaoMinutos, ativo, opcoes }: Props) {
  const [estado, acao, salvando] = useActionState<EstadoForm, FormData>(
    salvarCondicoes.bind(null, pacienteId),
    null
  );
  const [tipoAtual, setTipoAtual] = useState(tipo);
  const [valor, setValor] = useState(paraCampo(valorSessao));
  const [ativoAtual, setAtivoAtual] = useState(ativo);

  useEffect(() => {
    if (!estado) return;
    if (estado.ok) toast.success("Condições atualizadas", { description: estado.mensagem });
    else toast.error("Não foi possível salvar", { description: estado.mensagem });
  }, [estado]);

  const trocarTipo = (novo: "Padrao" | "Social") => {
    setTipoAtual(novo);
    setValor(paraCampo(novo === "Social" ? opcoes.valorSessaoSocialPadrao : opcoes.valorSessaoPadrao));
  };

  const desativando = ativo && !ativoAtual;

  return (
    <form action={acao} className="space-y-5" noValidate>
      <fieldset>
        <legend className="block text-sm font-medium text-ink mb-2">Tipo de atendimento</legend>
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
          {(["Padrao", "Social"] as const).map((t) => {
            const selecionado = tipoAtual === t;
            return (
              <label
                key={t}
                className={cn(
                  "flex flex-col gap-0.5 cursor-pointer rounded-xl border px-4 py-3 transition-colors",
                  "has-[:focus-visible]:ring-2 has-[:focus-visible]:ring-focus-ring",
                  selecionado
                    ? "border-brand bg-brand-soft/75"
                    : "border-line bg-surface-subtle/50 hover:bg-surface-hover/60"
                )}
              >
                <span className="flex items-center gap-2">
                  <input
                    type="radio"
                    name="tipo"
                    value={t}
                    checked={selecionado}
                    onChange={() => trocarTipo(t)}
                    className="h-4 w-4 accent-brand"
                  />
                  <span className="font-semibold text-sm text-ink">{t === "Social" ? "Social" : "Padrão"}</span>
                </span>
                <span className="text-xs pl-6 text-ink-muted tabular-nums">
                  Sugerido: {formatarMoeda(t === "Social" ? opcoes.valorSessaoSocialPadrao : opcoes.valorSessaoPadrao)}
                </span>
              </label>
            );
          })}
        </div>
      </fieldset>

      <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
        <div>
          <Label htmlFor="valorSessao">Valor da sessão (R$)</Label>
          <Input
            id="valorSessao"
            name="valorSessao"
            inputMode="decimal"
            autoComplete="off"
            required
            value={valor}
            onChange={(e) => setValor(e.target.value)}
            aria-describedby="valorSessao-ajuda"
            className="tabular-nums"
          />
          <p id="valorSessao-ajuda" className="text-xs mt-1.5 text-ink-muted tabular-nums">
            Entre {formatarMoeda(opcoes.valorMinimo)} e {formatarMoeda(opcoes.valorMaximo)}.
          </p>
        </div>

        <div>
          <Label htmlFor="duracaoMinutos">Duração da sessão</Label>
          <Select id="duracaoMinutos" name="duracaoMinutos" defaultValue={duracaoMinutos}>
            {opcoes.duracoesPermitidas.map((d) => (
              <option key={d} value={d}>
                {d} minutos
              </option>
            ))}
          </Select>
        </div>
      </div>

      <div className="rounded-xl border border-line bg-surface-subtle/50 p-4 space-y-3">
        <label className="flex items-start gap-3 cursor-pointer">
          <input
            type="checkbox"
            name="ativo"
            checked={ativoAtual}
            onChange={(e) => setAtivoAtual(e.target.checked)}
            aria-describedby="ativo-ajuda"
            className="mt-0.5 h-5 w-5 rounded accent-brand cursor-pointer"
          />
          <span>
            <span className="font-semibold text-sm text-ink">Paciente ativo</span>
            <span id="ativo-ajuda" className="block text-xs text-ink-muted mt-0.5">
              Pacientes desativados não conseguem agendar novas consultas online.
            </span>
          </span>
        </label>

        {desativando && (
          <Alert variant="amber">
            Ao salvar, as consultas <strong>aguardando pagamento</strong> deste paciente serão canceladas. Consultas já
            pagas continuam na agenda e precisam ser tratadas manualmente.
          </Alert>
        )}
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" disabled={salvando}>
          {salvando ? (
            <>
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Salvando...
            </>
          ) : (
            <>
              <Save className="h-4 w-4" aria-hidden="true" />
              Salvar alterações
            </>
          )}
        </Button>
        <p aria-live="polite" className={`text-sm font-medium ${estado?.ok ? "text-sage-text" : "text-danger-text"}`}>
          {estado?.mensagem}
        </p>
      </div>
    </form>
  );
}
