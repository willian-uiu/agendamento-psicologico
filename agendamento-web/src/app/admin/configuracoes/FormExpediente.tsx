"use client";

import { useActionState, useMemo, useState } from "react";
import { Copy, Loader2, Plus, Save, Trash2 } from "lucide-react";
import type { JanelaDto } from "@/lib/admin";
import { formatarDataHora } from "@/lib/api";
import { salvarExpediente, type EstadoExpediente } from "./actions";
import Feedback from "./Feedback";
import { Button } from "@/components/ui/Button";
import { Select } from "@/components/ui/Input";
import { Alert } from "@/components/ui/Alert";

type Janela = { inicio: string; fim: string };
type Dia = { aberto: boolean; janelas: Janela[] };

const DIAS = [
  { valor: 1, nome: "Segunda" },
  { valor: 2, nome: "Terça" },
  { valor: 3, nome: "Quarta" },
  { valor: 4, nome: "Quinta" },
  { valor: 5, nome: "Sexta" },
  { valor: 6, nome: "Sábado" },
  { valor: 0, nome: "Domingo" },
];
const DIAS_UTEIS = [1, 2, 3, 4, 5];

const paraMinutos = (h: string) => Number(h.slice(0, 2)) * 60 + Number(h.slice(3, 5));
const paraHora = (m: number) => `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;

type Props = { expediente: JanelaDto[]; passoMinutos: number; menorDuracao: number };

export default function FormExpediente({ expediente, passoMinutos, menorDuracao }: Props) {
  const [estado, acao, salvando] = useActionState<EstadoExpediente, FormData>(salvarExpediente, null);

  const opcoesHorario = useMemo(() => {
    const lista: string[] = [];
    for (let m = 6 * 60; m <= 23 * 60 + 30; m += passoMinutos) lista.push(paraHora(m));
    return lista;
  }, [passoMinutos]);

  const [dias, setDias] = useState<Record<number, Dia>>(() => {
    const inicial: Record<number, Dia> = {};
    for (const d of DIAS) {
      const janelas = expediente.filter((j) => j.dia === d.valor).map((j) => ({ inicio: j.inicio, fim: j.fim }));
      inicial[d.valor] = { aberto: janelas.length > 0, janelas };
    }
    return inicial;
  });

  const atualizarDia = (dia: number, novo: Dia) => setDias((atual) => ({ ...atual, [dia]: novo }));

  const alternarAberto = (dia: number, aberto: boolean) =>
    atualizarDia(dia, {
      aberto,
      janelas: aberto && dias[dia].janelas.length === 0 ? [{ inicio: "09:00", fim: "18:00" }] : dias[dia].janelas,
    });

  const adicionarJanela = (dia: number) => {
    const janelas = dias[dia].janelas;
    const ultimoFim = janelas.length ? paraMinutos(janelas[janelas.length - 1].fim) : 9 * 60;
    const inicio = Math.min(ultimoFim + 60, 22 * 60);
    atualizarDia(dia, {
      aberto: true,
      janelas: [...janelas, { inicio: paraHora(inicio), fim: paraHora(Math.min(inicio + 120, 23 * 60 + 30)) }],
    });
  };

  const alterarJanela = (dia: number, indice: number, campo: keyof Janela, valor: string) =>
    atualizarDia(dia, {
      ...dias[dia],
      janelas: dias[dia].janelas.map((j, i) => (i === indice ? { ...j, [campo]: valor } : j)),
    });

  const removerJanela = (dia: number, indice: number) => {
    const janelas = dias[dia].janelas.filter((_, i) => i !== indice);
    atualizarDia(dia, { aberto: janelas.length > 0, janelas });
  };

  const copiarParaDiasUteis = (origem: number) =>
    setDias((atual) => {
      const copia = { ...atual };
      for (const d of DIAS_UTEIS)
        if (d !== origem) copia[d] = { aberto: atual[origem].aberto, janelas: atual[origem].janelas.map((j) => ({ ...j })) };
      return copia;
    });

  const erros = useMemo(() => {
    const porDia: Record<number, string> = {};
    for (const d of DIAS) {
      const dia = dias[d.valor];
      if (!dia.aberto) continue;
      const ordenadas = [...dia.janelas].sort((a, b) => paraMinutos(a.inicio) - paraMinutos(b.inicio));
      for (const j of ordenadas) {
        if (paraMinutos(j.fim) <= paraMinutos(j.inicio)) {
          porDia[d.valor] = `O fim (${j.fim}) deve ser depois do início (${j.inicio}).`;
          break;
        }
        if (paraMinutos(j.fim) - paraMinutos(j.inicio) < menorDuracao) {
          porDia[d.valor] = `A janela ${j.inicio}–${j.fim} é menor que a menor sessão (${menorDuracao} min).`;
          break;
        }
      }
      if (!porDia[d.valor])
        for (let i = 1; i < ordenadas.length; i++)
          if (paraMinutos(ordenadas[i].inicio) < paraMinutos(ordenadas[i - 1].fim)) {
            porDia[d.valor] = `As janelas ${ordenadas[i - 1].inicio}–${ordenadas[i - 1].fim} e ${ordenadas[i].inicio}–${ordenadas[i].fim} se sobrepõem.`;
            break;
          }
    }
    return porDia;
  }, [dias, menorDuracao]);

  const temErros = Object.keys(erros).length > 0;
  const payload = JSON.stringify(
    DIAS.flatMap((d) =>
      dias[d.valor].aberto ? dias[d.valor].janelas.map((j) => ({ dia: d.valor, inicio: j.inicio, fim: j.fim })) : []
    )
  );

  return (
    <form action={acao} className="space-y-5">
      <input type="hidden" name="janelas" value={payload} />

      <ul className="divide-y divide-line">
        {DIAS.map((d) => {
          const dia = dias[d.valor];
          const idErro = `erro-dia-${d.valor}`;
          return (
            <li key={d.valor} className="py-4 first:pt-0">
              <fieldset aria-describedby={erros[d.valor] ? idErro : undefined}>
                <legend className="sr-only">{d.nome}</legend>
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                  <span aria-hidden="true" className="w-24 font-semibold text-sm text-ink">
                    {d.nome}
                  </span>
                  <label className="inline-flex items-center gap-2.5 cursor-pointer text-sm">
                    <input
                      type="checkbox"
                      checked={dia.aberto}
                      onChange={(e) => alternarAberto(d.valor, e.target.checked)}
                      className="h-4.5 w-4.5 rounded accent-brand cursor-pointer"
                    />
                    <span className={dia.aberto ? "font-medium text-ink" : "text-ink-muted"}>
                      {dia.aberto ? "Aberto" : "Fechado"}
                    </span>
                  </label>
                  {DIAS_UTEIS.includes(d.valor) && (
                    <button
                      type="button"
                      onClick={() => copiarParaDiasUteis(d.valor)}
                      className="ml-auto inline-flex items-center gap-1.5 text-xs font-medium text-ink-secondary hover:text-ink underline-offset-4 hover:underline rounded px-1.5 py-1 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                    >
                      <Copy className="h-3.5 w-3.5" aria-hidden="true" />
                      Copiar para dias úteis
                    </button>
                  )}
                </div>

                {dia.aberto && (
                  <div className="mt-3 space-y-2.5 sm:pl-28">
                    {dia.janelas.map((j, i) => (
                      <div key={i} className="flex flex-wrap items-center gap-2">
                        <span className="text-xs text-ink-muted">das</span>
                        <Select
                          aria-label={`${d.nome}, janela ${i + 1}: início`}
                          value={j.inicio}
                          onChange={(e) => alterarJanela(d.valor, i, "inicio", e.target.value)}
                          className="w-auto py-1.5 tabular-nums"
                        >
                          {opcoesHorario.map((h) => (
                            <option key={h} value={h}>
                              {h}
                            </option>
                          ))}
                        </Select>
                        <span className="text-xs text-ink-muted">às</span>
                        <Select
                          aria-label={`${d.nome}, janela ${i + 1}: fim`}
                          value={j.fim}
                          onChange={(e) => alterarJanela(d.valor, i, "fim", e.target.value)}
                          className="w-auto py-1.5 tabular-nums"
                        >
                          {opcoesHorario.map((h) => (
                            <option key={h} value={h}>
                              {h}
                            </option>
                          ))}
                        </Select>
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => removerJanela(d.valor, i)}
                          aria-label={`Remover janela ${j.inicio}–${j.fim} de ${d.nome}`}
                          className="text-danger-text hover:bg-danger-soft hover:text-danger-text"
                        >
                          <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                          Remover
                        </Button>
                      </div>
                    ))}
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={() => adicionarJanela(d.valor)}
                      className="text-ink-secondary"
                    >
                      <Plus className="h-3.5 w-3.5" aria-hidden="true" />
                      Adicionar janela
                    </Button>
                  </div>
                )}

                {erros[d.valor] && (
                  <p id={idErro} className="mt-2 sm:pl-28 text-xs font-medium text-danger-text">
                    {erros[d.valor]}
                  </p>
                )}
              </fieldset>
            </li>
          );
        })}
      </ul>

      <p className="rounded-xl border border-line bg-surface-subtle/60 px-4 py-3 text-xs text-ink-muted leading-relaxed">
        Folgas, férias e feriados continuam sendo bloqueados diretamente pelo Google Agenda: basta criar um evento como
        “Ocupado” no período desejado.
      </p>

      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" disabled={salvando || temErros}>
          {salvando ? (
            <>
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Salvando...
            </>
          ) : (
            <>
              <Save className="h-4 w-4" aria-hidden="true" />
              Salvar expediente
            </>
          )}
        </Button>
        {temErros && <span className="text-sm font-medium text-danger-text">Corrija os horários destacados para salvar.</span>}
        <Feedback estado={estado} />
      </div>

      {estado?.ok && estado.consultasFora && estado.consultasFora.length > 0 && (
        <Alert
          variant="amber"
          title={
            estado.consultasFora.length === 1
              ? "1 consulta já marcada ficou fora do novo expediente"
              : `${estado.consultasFora.length} consultas já marcadas ficaram fora do novo expediente`
          }
        >
          <p>Elas foram mantidas normalmente. Caso queira ajustar, combine uma remarcação com o paciente:</p>
          <ul className="mt-2 list-disc pl-5 space-y-0.5 tabular-nums">
            {estado.consultasFora.map((c) => (
              <li key={c.consultaId}>
                {formatarDataHora(c.dataHora)} — {c.nomePaciente} (
                {c.status === "Pendente" ? "aguardando pagamento" : c.status.toLowerCase()})
              </li>
            ))}
          </ul>
        </Alert>
      )}
    </form>
  );
}
