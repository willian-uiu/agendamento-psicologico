"use client";

import { useActionState, useState } from "react";
import { Loader2, Save } from "lucide-react";
import { salvarPerfil, type EstadoForm } from "./actions";
import Feedback from "./Feedback";
import { Button } from "@/components/ui/Button";
import { Input, Label, Select, Textarea } from "@/components/ui/Input";

type Props = {
  nomeExibicao: string;
  crp: string;
  abordagem: string;
  bio: string;
  modalidade: string;
  bioTamanhoMaximo: number;
};

const modalidades = ["Atendimento online", "Atendimento presencial", "Atendimento online e presencial"];

export default function FormPerfil({ nomeExibicao, crp, abordagem, bio, modalidade, bioTamanhoMaximo }: Props) {
  const [estado, acao, salvando] = useActionState<EstadoForm, FormData>(salvarPerfil, null);
  const [textoBio, setTextoBio] = useState(bio);
  const restante = bioTamanhoMaximo - textoBio.length;

  return (
    <form action={acao} className="space-y-5">
      <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
        <div>
          <Label htmlFor="nomeExibicao">Nome de exibição</Label>
          <Input
            id="nomeExibicao"
            name="nomeExibicao"
            required
            minLength={3}
            maxLength={120}
            defaultValue={nomeExibicao}
            autoComplete="name"
            placeholder="Ex.: Dra. Ana Souza"
          />
        </div>
        <div>
          <Label htmlFor="crp">CRP</Label>
          <Input
            id="crp"
            name="crp"
            required
            defaultValue={crp}
            inputMode="numeric"
            placeholder="00/000000"
            pattern="\d{2}/\d{4,6}"
            aria-describedby="crp-ajuda"
          />
          <p id="crp-ajuda" className="text-xs mt-1.5 text-ink-muted">
            Região e número, por exemplo 06/123456.
          </p>
        </div>
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
        <div>
          <Label htmlFor="abordagem">Abordagem / especialidade</Label>
          <Input
            id="abordagem"
            name="abordagem"
            maxLength={120}
            defaultValue={abordagem}
            placeholder="Ex.: Terapia Cognitivo-Comportamental"
          />
        </div>
        <div>
          <Label htmlFor="modalidade">Modalidade</Label>
          <Select id="modalidade" name="modalidade" defaultValue={modalidade}>
            {!modalidades.includes(modalidade) && modalidade && <option value={modalidade}>{modalidade}</option>}
            {modalidades.map((m) => (
              <option key={m} value={m}>
                {m}
              </option>
            ))}
          </Select>
        </div>
      </div>

      <div>
        <Label htmlFor="bio">Apresentação (bio)</Label>
        <Textarea
          id="bio"
          name="bio"
          rows={4}
          maxLength={bioTamanhoMaximo}
          value={textoBio}
          onChange={(e) => setTextoBio(e.target.value)}
          aria-describedby="bio-contador"
          placeholder="Apresente-se aos pacientes em poucas linhas."
        />
        <p
          id="bio-contador"
          className={`text-xs mt-1.5 text-right tabular-nums ${restante < 50 ? "text-amber-text font-medium" : "text-ink-muted"}`}
        >
          {restante} caracteres restantes
        </p>
      </div>

      <div className="flex flex-wrap items-center gap-3 pt-1">
        <Button type="submit" disabled={salvando}>
          {salvando ? (
            <>
              <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
              Salvando...
            </>
          ) : (
            <>
              <Save className="h-4 w-4" aria-hidden="true" />
              Salvar perfil público
            </>
          )}
        </Button>
        <Feedback estado={estado} />
      </div>
    </form>
  );
}
