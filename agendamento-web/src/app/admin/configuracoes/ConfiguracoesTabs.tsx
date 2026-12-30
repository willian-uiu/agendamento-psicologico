"use client";

import { Clock, Sparkles, UserRound } from "lucide-react";
import type { Configuracoes } from "@/lib/admin";
import FormPerfil from "./FormPerfil";
import FormExpediente from "./FormExpediente";
import FormSessoes from "./FormSessoes";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/Tabs";

export default function ConfiguracoesTabs({ c }: { c: Configuracoes }) {
  return (
    <Tabs defaultValue="perfil">
      <TabsList aria-label="Seções de configuração">
        <TabsTrigger value="perfil">
          <UserRound className="h-4 w-4" aria-hidden="true" />
          Perfil público
        </TabsTrigger>
        <TabsTrigger value="expediente">
          <Clock className="h-4 w-4" aria-hidden="true" />
          Expediente
        </TabsTrigger>
        <TabsTrigger value="sessoes">
          <Sparkles className="h-4 w-4" aria-hidden="true" />
          Sessões e pacotes
        </TabsTrigger>
      </TabsList>

      <TabsContent value="perfil">
        <section
          aria-labelledby="perfil-title"
          className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-5"
        >
          <div>
            <h2 id="perfil-title" className="font-serif text-xl font-semibold text-ink">
              Perfil público
            </h2>
            <p className="text-sm text-ink-muted mt-1">
              Como você aparece na página de agendamento e na tela de login.
            </p>
          </div>
          <FormPerfil
            nomeExibicao={c.nomeExibicao}
            crp={c.crp}
            abordagem={c.abordagem}
            bio={c.bio}
            modalidade={c.modalidade}
            bioTamanhoMaximo={c.bioTamanhoMaximo}
          />
        </section>
      </TabsContent>

      <TabsContent value="expediente">
        <section
          aria-labelledby="horario-title"
          className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-5"
        >
          <div>
            <h2 id="horario-title" className="font-serif text-xl font-semibold text-ink">
              Horário de atendimento
            </h2>
            <p className="text-sm text-ink-muted mt-1">
              Dias e janelas em que os pacientes podem agendar. Eventos ocupados no Google Agenda continuam bloqueando horários.
            </p>
          </div>
          <FormExpediente
            expediente={c.expediente}
            passoMinutos={c.passoHorarioMinutos}
            menorDuracao={Math.min(...c.duracoesPermitidas)}
          />
        </section>
      </TabsContent>

      <TabsContent value="sessoes">
        <section
          aria-labelledby="sessoes-title"
          className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-5"
        >
          <div>
            <h2 id="sessoes-title" className="font-serif text-xl font-semibold text-ink">
              Sessões, valores e pacotes
            </h2>
            <p className="text-sm text-ink-muted mt-1">
              Valores sugeridos, durações oferecidas e regra de desconto progressivo em pacotes.
            </p>
          </div>
          <FormSessoes
            valorSessaoPadrao={c.valorSessaoPadrao}
            valorSessaoSocialPadrao={c.valorSessaoSocialPadrao}
            duracoesPermitidas={c.duracoesPermitidas}
            duracaoPadraoMinutos={c.duracaoPadraoMinutos}
            quantidadeMinimaPacote={c.quantidadeMinimaPacote}
            descontoPacotePercentual={c.descontoPacotePercentual}
            precosDuracao={c.precosDuracao}
            duracoesDisponiveis={c.duracoesDisponiveis}
            valorMinimo={c.valorMinimo}
            valorMaximo={c.valorMaximo}
            quantidadeMinimaPacoteMin={c.quantidadeMinimaPacoteMin}
            quantidadeMinimaPacoteMax={c.quantidadeMinimaPacoteMax}
            descontoPacoteMaximo={c.descontoPacoteMaximo}
            duracaoMinimaDescontoPacote={c.duracaoMinimaDescontoPacote}
          />
        </section>
      </TabsContent>
    </Tabs>
  );
}
