"use client";

import { useEffect, useState } from "react";
import { Calendar, CalendarSync, ClipboardPen, FileText, Sparkles, UserCog } from "lucide-react";
import type { Opcoes, PacienteDetalhe } from "@/lib/admin";
import { formatarData, formatarDataHora, formatarMoeda } from "@/lib/api";
import { rotuloFormaPagamento, rotuloStatusConsulta } from "../../ui";
import FormCondicoes from "./FormCondicoes";
import FormEvolucao from "./FormEvolucao";
import BotaoCancelarConsulta from "./BotaoCancelarConsulta";
import BotaoReagendarConsulta from "./BotaoReagendarConsulta";
import ModalStatusPagamento from "./ModalStatusPagamento";
import { ZonaRiscoExcluirPaciente } from "./AcoesSoftDeletePaciente";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/Tabs";
import { Alert } from "@/components/ui/Alert";
import { Badge, type BadgeVariant } from "@/components/ui/Badge";
import { EmptyState } from "@/components/ui/EmptyState";

const varianteStatus: Record<string, BadgeVariant> = {
  Confirmada: "sage",
  Paga: "sage",
  Cancelada: "danger",
  Pendente: "amber",
  AguardandoRemarcacao: "amber",
};

type Props = {
  paciente: PacienteDetalhe;
  opcoes: Opcoes;
};

export default function PacienteDetalheTabs({ paciente, opcoes }: Props) {
  const [aba, setAba] = useState<"evolucoes" | "consultas" | "cadastro">("evolucoes");

  // Garante compatibilidade com links diretos como /admin/pacientes/[id]#evolucoes
  useEffect(() => {
    const aplicarHash = () => {
      const hash = window.location.hash.replace("#", "");
      if (hash === "consultas" || hash === "cadastro" || hash === "evolucoes") {
        setAba(hash);
      }
    };
    aplicarHash();
    window.addEventListener("hashchange", aplicarHash);
    return () => window.removeEventListener("hashchange", aplicarHash);
  }, []);

  const dadosCadastrais: [string, string | null][] = [
    ["E-mail", paciente.email],
    ["CPF", paciente.cpf],
    ["WhatsApp", paciente.telefoneWhatsApp],
    ["Data de nascimento", formatarData(paciente.dataNascimento)],
    ["CEP", paciente.cep],
    ["Endereço", paciente.enderecoCompleto],
    [
      "Contato de emergência",
      [paciente.nomeContatoEmergencia, paciente.numeroContatoEmergencia].filter(Boolean).join(" · ") || null,
    ],
    ["Cadastrado em", formatarData(paciente.dataCadastro)],
  ];

  return (
    <Tabs value={aba} onValueChange={(v) => setAba(v as typeof aba)}>
      <TabsList aria-label="Seções da ficha do paciente">
        <TabsTrigger value="evolucoes">
          <ClipboardPen className="h-4 w-4" aria-hidden="true" />
          Evolução clínica
          <span className="ml-0.5 rounded-full bg-brand-soft px-1.5 py-0.2 text-[11px] font-bold text-ink tabular-nums">
            {paciente.evolucoes.length}
          </span>
        </TabsTrigger>
        <TabsTrigger value="consultas">
          <Calendar className="h-4 w-4" aria-hidden="true" />
          Consultas
          <span className="ml-0.5 rounded-full bg-brand-soft px-1.5 py-0.2 text-[11px] font-bold text-ink tabular-nums">
            {paciente.consultas.length}
          </span>
        </TabsTrigger>
        <TabsTrigger value="cadastro">
          <UserCog className="h-4 w-4" aria-hidden="true" />
          Cadastro e condições
        </TabsTrigger>
      </TabsList>

      {/* Aba 1: Evolução Clínica (padrão) */}
      <TabsContent value="evolucoes" id="evolucoes">
        <div className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-6">
          <div>
            <h2 className="font-serif text-xl font-semibold text-ink">Prontuário — Evolução clínica</h2>
            <p className="text-sm text-ink-muted mt-0.5">
              Registre novas anotações e consulte o histórico cronológico das sessões.
            </p>
          </div>

          {paciente.excluidoEm ? (
            <Alert variant="info">
              Prontuário em modo somente leitura. Restaure o paciente no topo da página para registrar novas evoluções.
            </Alert>
          ) : (
            <FormEvolucao pacienteId={paciente.id} />
          )}

          <div className="pt-5 border-t border-line space-y-4">
            <h3 className="text-sm font-semibold uppercase tracking-wide text-ink-muted">
              Registros anteriores ({paciente.evolucoes.length})
            </h3>
            {paciente.evolucoes.length === 0 ? (
              <EmptyState
                icon={<FileText className="h-5 w-5" aria-hidden="true" />}
                title="Nenhuma evolução registrada"
                description="Use o formulário acima para registrar o primeiro acompanhamento clínico."
                className="py-8"
              />
            ) : (
              <ol className="space-y-3.5">
                {paciente.evolucoes.map((e) => (
                  <li
                    key={e.id}
                    className="rounded-2xl border border-line bg-surface-subtle/55 p-4 sm:p-5 space-y-2"
                  >
                    <p className="text-xs font-semibold text-ink-secondary tabular-nums">
                      <time dateTime={e.dataRegistro}>{formatarDataHora(e.dataRegistro)}</time>
                    </p>
                    <p className="whitespace-pre-wrap text-sm text-ink leading-relaxed">{e.notas}</p>
                  </li>
                ))}
              </ol>
            )}
          </div>
        </div>
      </TabsContent>

      {/* Aba 2: Histórico de Consultas */}
      <TabsContent value="consultas" id="consultas">
        <section className="rounded-2xl border border-line bg-surface shadow-xs overflow-hidden">
          <div className="px-5 sm:px-6 py-4 border-b border-line">
            <h2 className="font-serif text-xl font-semibold text-ink">Histórico de consultas</h2>
          </div>

          {paciente.consultas.length === 0 ? (
            <div className="p-6">
              <EmptyState
                icon={<Calendar className="h-5 w-5" aria-hidden="true" />}
                title="Nenhuma consulta registrada"
                description="As sessões agendadas por este paciente aparecerão aqui."
              />
            </div>
          ) : (
            <>
              {/* Cards no mobile */}
              <ul className="divide-y divide-line md:hidden">
                {paciente.consultas.map((c) => {
                  const estavaPaga =
                    c.status === "Confirmada" || c.status === "Paga" || c.status === "AguardandoRemarcacao";
                  const dataFmt = formatarDataHora(c.dataHora);
                  const formaLabel = rotuloFormaPagamento(c.formaPagamento, c.parcelas);
                  const temAcaoPagamento =
                    c.podeConfirmarPagamentoManual || c.podeReverterPagamentoManual || c.podeEstornarPassada;
                  const qtdPendentesNoPacote = c.pacoteId
                    ? paciente.consultas.filter((item) => item.pacoteId === c.pacoteId && item.status === "Pendente")
                        .length
                    : 0;
                  return (
                    <li key={c.id} className="p-4 space-y-2.5">
                      <div className="flex items-start justify-between gap-2">
                        <div>
                          <p className="font-semibold text-sm text-ink tabular-nums">{dataFmt}</p>
                          <p className="text-xs text-ink-muted tabular-nums mt-0.5">
                            {c.duracaoMinutos} min · <strong className="text-ink">{formatarMoeda(c.valor)}</strong>
                          </p>
                        </div>
                        <Badge variant={varianteStatus[c.status] ?? "outline"}>
                          {rotuloStatusConsulta[c.status] ?? c.status}
                        </Badge>
                      </div>

                      <div className="flex flex-wrap gap-1.5">
                        {formaLabel && <Badge variant="default">{formaLabel}</Badge>}
                        {c.descontoPercentual > 0 && (
                          <Badge variant="sage">
                            <Sparkles className="h-3 w-3" aria-hidden="true" />
                            Pacote -{c.descontoPercentual}%
                          </Badge>
                        )}
                        {c.quantidadeReagendamentos > 0 && (
                          <Badge variant="outline">
                            <CalendarSync className="h-3 w-3" aria-hidden="true" />
                            Reagendada {c.quantidadeReagendamentos}×
                          </Badge>
                        )}
                      </div>

                      {c.pagamentoAlteradoManualmenteEm && (
                        <p className="text-xs text-ink-muted rounded-xl bg-surface-subtle px-3 py-2">
                          Pagamento ajustado manualmente em {formatarDataHora(c.pagamentoAlteradoManualmenteEm)}
                          {c.pagamentoAlteradoManualmentePor ? ` por ${c.pagamentoAlteradoManualmentePor}` : ""}
                          {c.observacaoPagamento ? ` — ${c.observacaoPagamento}` : ""}
                        </p>
                      )}

                      {c.canceladaPor && (
                        <p className="text-xs text-ink-muted rounded-xl bg-surface-subtle px-3 py-2">
                          Cancelada por {c.canceladaPor}
                          {c.motivoCancelamento ? ` — ${c.motivoCancelamento}` : ""}
                        </p>
                      )}

                      {(temAcaoPagamento || c.podeReagendar || c.podeCancelar) && (
                        <div className="flex flex-wrap items-center gap-2">
                          {temAcaoPagamento && (
                            <ModalStatusPagamento
                              pacienteId={paciente.id}
                              consulta={c}
                              qtdPendentesNoPacote={qtdPendentesNoPacote}
                            />
                          )}
                          {c.podeReagendar && (
                            <BotaoReagendarConsulta
                              pacienteId={paciente.id}
                              consultaId={c.id}
                              dataHoraAtual={c.dataHora}
                              duracaoMinutos={c.duracaoMinutos}
                            />
                          )}
                          {c.podeCancelar && (
                            <BotaoCancelarConsulta
                              pacienteId={paciente.id}
                              consultaId={c.id}
                              estavaPaga={estavaPaga}
                              resumoData={dataFmt}
                            />
                          )}
                        </div>
                      )}
                    </li>
                  );
                })}
              </ul>

              {/* Tabela no desktop */}
              <div className="hidden md:block overflow-x-auto">
                <table className="w-full text-left text-sm border-collapse">
                  <thead>
                    <tr className="bg-surface-subtle/60 border-b border-line text-xs uppercase tracking-wide text-ink-muted">
                      <th scope="col" className="px-6 py-3 font-semibold">Data e hora</th>
                      <th scope="col" className="px-6 py-3 font-semibold text-right">Duração</th>
                      <th scope="col" className="px-6 py-3 font-semibold text-right">Valor</th>
                      <th scope="col" className="px-6 py-3 font-semibold">Situação</th>
                      <th scope="col" className="px-6 py-3 font-semibold text-right">Ação</th>
                    </tr>
                  </thead>
                  <tbody>
                    {paciente.consultas.map((c) => {
                      const estavaPaga =
                        c.status === "Confirmada" || c.status === "Paga" || c.status === "AguardandoRemarcacao";
                      const dataFmt = formatarDataHora(c.dataHora);
                      const formaLabel = rotuloFormaPagamento(c.formaPagamento, c.parcelas);
                      const temAcaoPagamento =
                        c.podeConfirmarPagamentoManual || c.podeReverterPagamentoManual || c.podeEstornarPassada;
                      const qtdPendentesNoPacote = c.pacoteId
                        ? paciente.consultas.filter((item) => item.pacoteId === c.pacoteId && item.status === "Pendente")
                            .length
                        : 0;
                      return (
                        <tr key={c.id} className="border-b border-line/60 last:border-none align-top">
                          <td className="px-6 py-3.5 tabular-nums font-medium text-ink">
                            {dataFmt}
                            {c.quantidadeReagendamentos > 0 && (
                              <span className="block text-xs font-normal text-ink-muted mt-0.5">
                                Reagendada {c.quantidadeReagendamentos}×
                                {c.dataHoraAnterior ? ` (antes: ${formatarDataHora(c.dataHoraAnterior)})` : ""}
                              </span>
                            )}
                          </td>
                          <td className="px-6 py-3.5 text-right tabular-nums text-ink-secondary">
                            {c.duracaoMinutos} min
                          </td>
                          <td className="px-6 py-3.5 text-right tabular-nums font-medium text-ink">
                            {formatarMoeda(c.valor)}
                            {c.descontoPercentual > 0 && (
                              <span className="block text-xs text-sage-text font-semibold">
                                Pacote (-{c.descontoPercentual}%)
                              </span>
                            )}
                          </td>
                          <td className="px-6 py-3.5">
                            <div className="flex flex-wrap items-center gap-1.5">
                              <Badge variant={varianteStatus[c.status] ?? "outline"}>
                                {rotuloStatusConsulta[c.status] ?? c.status}
                              </Badge>
                              {formaLabel && <Badge variant="default">{formaLabel}</Badge>}
                            </div>
                            {c.pagamentoAlteradoManualmenteEm && (
                              <p className="text-xs text-ink-muted mt-1.5 max-w-xs">
                                Ajustado manualmente em {formatarDataHora(c.pagamentoAlteradoManualmenteEm)}
                                {c.observacaoPagamento ? ` — ${c.observacaoPagamento}` : ""}
                              </p>
                            )}
                            {c.canceladaPor && (
                              <p className="text-xs text-ink-muted mt-1.5 max-w-xs">
                                Cancelada por {c.canceladaPor}
                                {c.motivoCancelamento ? ` — ${c.motivoCancelamento}` : ""}
                              </p>
                            )}
                          </td>
                          <td className="px-6 py-3.5 text-right">
                            {temAcaoPagamento || c.podeReagendar || c.podeCancelar ? (
                              <div className="inline-flex flex-wrap items-center justify-end gap-2">
                                {temAcaoPagamento && (
                                  <ModalStatusPagamento
                                    pacienteId={paciente.id}
                                    consulta={c}
                                    qtdPendentesNoPacote={qtdPendentesNoPacote}
                                  />
                                )}
                                {c.podeReagendar && (
                                  <BotaoReagendarConsulta
                                    pacienteId={paciente.id}
                                    consultaId={c.id}
                                    dataHoraAtual={c.dataHora}
                                    duracaoMinutos={c.duracaoMinutos}
                                  />
                                )}
                                {c.podeCancelar && (
                                  <BotaoCancelarConsulta
                                    pacienteId={paciente.id}
                                    consultaId={c.id}
                                    estavaPaga={estavaPaga}
                                    resumoData={dataFmt}
                                  />
                                )}
                              </div>
                            ) : (
                              <span className="text-xs text-ink-muted">—</span>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </section>
      </TabsContent>

      {/* Aba 3: Cadastro e Condições */}
      <TabsContent value="cadastro" id="cadastro">
        <div className="space-y-6">
          <div className="grid grid-cols-1 lg:grid-cols-5 gap-6 items-start">
            <section
              aria-labelledby="condicoes-title"
              className="lg:col-span-3 rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-5"
            >
              <div>
                <h2 id="condicoes-title" className="font-serif text-xl font-semibold text-ink">
                  Condições de atendimento
                </h2>
                <p className="text-sm text-ink-muted mt-1">
                  Valem para os próximos agendamentos. Consultas já marcadas mantêm valor e duração originais.
                </p>
              </div>

              {paciente.excluidoEm ? (
                <Alert variant="info">
                  Edição bloqueada enquanto o paciente estiver excluído. Restaure o cadastro para alterar condições de atendimento.
                </Alert>
              ) : (
                <FormCondicoes
                  pacienteId={paciente.id}
                  tipo={paciente.tipo}
                  valorSessao={paciente.valorSessao}
                  duracaoMinutos={paciente.duracaoMinutos}
                  ativo={paciente.ativo}
                  opcoes={opcoes}
                />
              )}

              {paciente.condicoesAtualizadasEm && (
                <p className="text-xs pt-4 border-t border-line text-ink-muted">
                  Última alteração em {formatarDataHora(paciente.condicoesAtualizadasEm)} por{" "}
                  {paciente.condicoesAtualizadasPor}.
                </p>
              )}
            </section>

            <section
              aria-labelledby="cadastro-title"
              className="lg:col-span-2 rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-4"
            >
              <h2 id="cadastro-title" className="font-serif text-xl font-semibold text-ink">
                Dados cadastrais
              </h2>
              <dl className="divide-y divide-line/70 text-sm">
                {dadosCadastrais.map(([rotulo, valor]) => (
                  <div key={rotulo} className="py-2.5 first:pt-0 last:pb-0">
                    <dt className="text-xs font-medium text-ink-muted">{rotulo}</dt>
                    <dd className="font-medium text-ink break-words mt-0.5">{valor || "—"}</dd>
                  </div>
                ))}
              </dl>
              <p className="text-xs text-ink-muted pt-2 border-t border-line">
                Os dados cadastrais são preenchidos e mantidos pelo próprio paciente.
              </p>
            </section>
          </div>

          {!paciente.excluidoEm && (
            <ZonaRiscoExcluirPaciente pacienteId={paciente.id} nomePaciente={paciente.nome} />
          )}
        </div>
      </TabsContent>
    </Tabs>
  );
}
