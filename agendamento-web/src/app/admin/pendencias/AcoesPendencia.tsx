"use client";

import { useActionState, useEffect, useState } from "react";
import { CalendarSync, CheckCircle2, Loader2, RefreshCw } from "lucide-react";
import { toast } from "sonner";
import { obterHorarios, remarcar, resolverPendencia, tentarNovamente, type EstadoForm } from "./actions";
import { Button } from "@/components/ui/Button";
import { Label, Select, Textarea } from "@/components/ui/Input";
import { Alert } from "@/components/ui/Alert";

type Props = { id: string; tipo: string; nomePaciente: string };

const formatarOpcao = (iso: string) =>
  new Date(iso).toLocaleString("pt-BR", {
    timeZone: "America/Sao_Paulo",
    weekday: "short",
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  });

function Mensagem({ estado }: { estado: EstadoForm }) {
  if (!estado) return null;
  return (
    <p aria-live="polite" className={`text-sm font-medium ${estado.ok ? "text-sage-text" : "text-danger-text"}`}>
      {estado.mensagem}
    </p>
  );
}

export default function AcoesPendencia({ id, tipo, nomePaciente }: Props) {
  const [painel, setPainel] = useState<"nenhum" | "remarcar" | "resolver">("nenhum");
  const [horarios, setHorarios] = useState<string[] | null>(null);
  const [erroHorarios, setErroHorarios] = useState<string | null>(null);
  const [carregando, setCarregando] = useState(false);

  const [estadoRetry, acaoRetry, enviandoRetry] = useActionState<EstadoForm, FormData>(
    tentarNovamente.bind(null, id),
    null
  );
  const [estadoRemarcar, acaoRemarcar, enviandoRemarcar] = useActionState<EstadoForm, FormData>(
    remarcar.bind(null, id),
    null
  );
  const [estadoResolver, acaoResolver, enviandoResolver] = useActionState<EstadoForm, FormData>(
    resolverPendencia.bind(null, id),
    null
  );

  useEffect(() => {
    if (!estadoRetry) return;
    if (estadoRetry.ok) toast.success("Ação concluída", { description: estadoRetry.mensagem });
    else toast.error("Falha ao executar", { description: estadoRetry.mensagem });
  }, [estadoRetry]);

  useEffect(() => {
    if (!estadoRemarcar) return;
    if (estadoRemarcar.ok) toast.success("Consulta remarcada", { description: estadoRemarcar.mensagem });
    else toast.error("Falha ao remarcar", { description: estadoRemarcar.mensagem });
  }, [estadoRemarcar]);

  useEffect(() => {
    if (!estadoResolver) return;
    if (estadoResolver.ok) toast.success("Pendência resolvida", { description: estadoResolver.mensagem });
    else toast.error("Falha ao resolver", { description: estadoResolver.mensagem });
  }, [estadoResolver]);

  const abrirRemarcar = async () => {
    if (painel === "remarcar") {
      setPainel("nenhum");
      return;
    }
    setPainel("remarcar");
    setCarregando(true);
    setErroHorarios(null);
    const resultado = await obterHorarios(id);
    if (Array.isArray(resultado)) setHorarios(resultado);
    else setErroHorarios(resultado.erro);
    setCarregando(false);
  };

  return (
    <div className="space-y-3 pt-2 border-t border-line">
      <div className="flex flex-wrap gap-2">
        {tipo === "PagaSemHorario" ? (
          <Button
            variant="primary"
            size="sm"
            onClick={abrirRemarcar}
            aria-expanded={painel === "remarcar"}
          >
            <CalendarSync className="h-4 w-4" aria-hidden="true" />
            Remarcar sessão
          </Button>
        ) : tipo === "ConsultaCanceladaPaga" ? null : (
          <form action={acaoRetry}>
            <Button type="submit" variant="primary" size="sm" disabled={enviandoRetry}>
              {enviandoRetry ? (
                <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              ) : (
                <RefreshCw className="h-4 w-4" aria-hidden="true" />
              )}
              {enviandoRetry
                ? "Processando..."
                : tipo === "FalhaAgendaGoogle"
                  ? "Tentar novamente"
                  : "Reenviar e-mail"}
            </Button>
          </form>
        )}

        <Button
          variant="secondary"
          size="sm"
          onClick={() => setPainel(painel === "resolver" ? "nenhum" : "resolver")}
          aria-expanded={painel === "resolver"}
        >
          <CheckCircle2 className="h-4 w-4" aria-hidden="true" />
          Marcar como resolvida
        </Button>
      </div>

      <Mensagem estado={estadoRetry} />

      {painel === "remarcar" && (
        <form
          action={acaoRemarcar}
          className="p-4 rounded-xl bg-surface-subtle/70 border border-line space-y-3"
        >
          {carregando ? (
            <p className="text-sm text-ink-muted flex items-center gap-2" aria-busy="true">
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Carregando horários livres nos próximos 7 dias...
            </p>
          ) : erroHorarios ? (
            <Alert variant="danger">{erroHorarios}</Alert>
          ) : horarios && horarios.length === 0 ? (
            <p className="text-sm text-ink-muted">
              Nenhum horário livre nos próximos 7 dias com a duração desta consulta.
            </p>
          ) : horarios ? (
            <>
              <div>
                <Label htmlFor={`dataHora-${id}`}>Novo horário para {nomePaciente}</Label>
                <Select id={`dataHora-${id}`} name="dataHora" required>
                  {horarios.map((h) => (
                    <option key={h} value={h}>
                      {formatarOpcao(h)}
                    </option>
                  ))}
                </Select>
              </div>
              <div className="flex flex-wrap items-center gap-3">
                <Button type="submit" size="sm" disabled={enviandoRemarcar}>
                  {enviandoRemarcar ? "Remarcando..." : "Confirmar remarcação"}
                </Button>
                <Mensagem estado={estadoRemarcar} />
              </div>
            </>
          ) : null}
        </form>
      )}

      {painel === "resolver" && (
        <form
          action={acaoResolver}
          className="p-4 rounded-xl bg-surface-subtle/70 border border-line space-y-3"
        >
          <div>
            <Label htmlFor={`observacao-${id}`}>Observação de encerramento (opcional)</Label>
            <Textarea
              id={`observacao-${id}`}
              name="observacao"
              rows={2}
              maxLength={500}
              placeholder="Ex.: valor devolvido via Pix em 10/10"
            />
          </div>
          <div className="flex flex-wrap items-center gap-3">
            <Button type="submit" size="sm" disabled={enviandoResolver}>
              {enviandoResolver ? "Salvando..." : "Confirmar resolução"}
            </Button>
            <Mensagem estado={estadoResolver} />
          </div>
        </form>
      )}
    </div>
  );
}
