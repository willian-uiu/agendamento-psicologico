"use client";

import { useCallback, useState } from "react";
import { CalendarSync } from "lucide-react";
import { toast } from "sonner";
import ModalReagendarConsulta from "@/app/components/ModalReagendarConsulta";
import { obterHorariosReagendamentoAdmin, reagendarConsultaAdmin } from "../actions";
import { Button } from "@/components/ui/Button";

type Props = {
  pacienteId: string;
  consultaId: string;
  dataHoraAtual: string;
  duracaoMinutos: number;
};

export default function BotaoReagendarConsulta({
  pacienteId,
  consultaId,
  dataHoraAtual,
  duracaoMinutos,
}: Props) {
  const [aberto, setAberto] = useState(false);

  const carregarHorarios = useCallback(async () => {
    const res = await obterHorariosReagendamentoAdmin(consultaId);
    if (!Array.isArray(res)) throw new Error(res.erro);
    return res;
  }, [consultaId]);

  const confirmar = async (novaDataHora: string) => {
    const res = await reagendarConsultaAdmin(pacienteId, consultaId, novaDataHora);
    if (!res?.ok) {
      toast.error("Não foi possível reagendar", {
        description: res?.mensagem ?? "Escolha outro horário e tente novamente.",
      });
      throw new Error(res?.mensagem ?? "Erro ao reagendar");
    }
    toast.success("Consulta reagendada", { description: res.mensagem });
  };

  return (
    <>
      <Button variant="secondary" size="sm" onClick={() => setAberto(true)}>
        <CalendarSync className="h-3.5 w-3.5" aria-hidden="true" />
        Reagendar
      </Button>

      <ModalReagendarConsulta
        aberto={aberto}
        onOpenChange={setAberto}
        consultaId={consultaId}
        dataHoraAtual={dataHoraAtual}
        duracaoMinutos={duracaoMinutos}
        carregarHorarios={carregarHorarios}
        onConfirmar={confirmar}
      />
    </>
  );
}
