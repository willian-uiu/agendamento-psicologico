import Link from "next/link";
import { notFound } from "next/navigation";
import { ChevronRight, Clock, Mail, Phone, Wallet } from "lucide-react";
import { apiAdmin, ehUuidValido, exigirAdmin, type Opcoes, type PacienteDetalhe } from "@/lib/admin";
import { formatarMoeda } from "@/lib/api";
import { rotuloTipo } from "../../ui";
import { Alert } from "@/components/ui/Alert";
import { Badge } from "@/components/ui/Badge";
import PacienteDetalheTabs from "./PacienteDetalheTabs";
import { BannerPacienteExcluido } from "./AcoesSoftDeletePaciente";

export default async function PacienteDetalhePage({ params }: { params: Promise<{ id: string }> }) {
  await exigirAdmin();
  const { id } = await params;
  if (!ehUuidValido(id)) notFound();

  const [resPaciente, resOpcoes] = await Promise.all([
    apiAdmin(`/api/admin/pacientes/${encodeURIComponent(id)}`),
    apiAdmin(`/api/admin/pacientes/opcoes`),
  ]);

  if (resPaciente.status === 404) notFound();
  if (!resPaciente.ok || !resOpcoes.ok) {
    return (
      <Alert variant="danger" title="Erro ao carregar paciente">
        Não foi possível carregar os dados do paciente (HTTP {resPaciente.ok ? resOpcoes.status : resPaciente.status}).
      </Alert>
    );
  }

  const paciente: PacienteDetalhe = await resPaciente.json();
  const opcoes: Opcoes = await resOpcoes.json();

  return (
    <div className="space-y-6">
      <nav aria-label="Trilha de navegação" className="text-xs sm:text-sm">
        <ol className="flex items-center gap-1.5 text-ink-muted">
          <li>
            <Link
              href="/admin/pacientes"
              className="font-medium text-ink-secondary hover:text-ink underline-offset-4 hover:underline rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
            >
              Pacientes
            </Link>
          </li>
          <li aria-hidden="true">
            <ChevronRight className="h-3.5 w-3.5" />
          </li>
          <li aria-current="page" className="font-medium text-ink truncate">
            {paciente.nome}
          </li>
        </ol>
      </nav>

      {/* Cabeçalho resumo da ficha */}
      <header className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex flex-wrap items-center gap-2.5">
            <h1 className="font-serif text-2xl sm:text-3xl font-semibold tracking-tight text-ink">
              {paciente.nome}
            </h1>
            <Badge variant={paciente.tipo === "Social" ? "brand" : "outline"}>{rotuloTipo(paciente.tipo)}</Badge>
            <Badge variant={paciente.excluidoEm ? "amber" : paciente.ativo ? "sage" : "danger"}>
              {paciente.excluidoEm ? "Excluído" : paciente.ativo ? "Ativo" : "Desativado"}
            </Badge>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-x-5 gap-y-2 text-xs sm:text-sm text-ink-muted">
          <span className="inline-flex items-center gap-1.5 tabular-nums font-medium text-ink">
            <Wallet className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
            {formatarMoeda(paciente.valorSessao)}
          </span>
          <span className="inline-flex items-center gap-1.5 tabular-nums">
            <Clock className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
            {paciente.duracaoMinutos} min
          </span>
          {paciente.telefoneWhatsApp && (
            <span className="inline-flex items-center gap-1.5 tabular-nums">
              <Phone className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
              {paciente.telefoneWhatsApp}
            </span>
          )}
          <span className="inline-flex items-center gap-1.5 truncate">
            <Mail className="h-4 w-4 text-ink-secondary shrink-0" aria-hidden="true" />
            <span className="truncate">{paciente.email}</span>
          </span>
        </div>
      </header>

      {paciente.excluidoEm && (
        <BannerPacienteExcluido
          pacienteId={paciente.id}
          excluidoEm={paciente.excluidoEm}
          excluidoPor={paciente.excluidoPor}
        />
      )}

      <PacienteDetalheTabs paciente={paciente} opcoes={opcoes} />
    </div>
  );
}
