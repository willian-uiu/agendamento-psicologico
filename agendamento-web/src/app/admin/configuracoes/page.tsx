import { apiAdmin, exigirAdmin, type Configuracoes } from "@/lib/admin";
import { Alert } from "@/components/ui/Alert";
import ConfiguracoesTabs from "./ConfiguracoesTabs";

export default async function ConfiguracoesPage() {
  await exigirAdmin();
  const res = await apiAdmin("/api/admin/configuracoes");
  if (!res.ok) {
    return (
      <Alert variant="danger" title="Erro ao carregar configurações">
        Não foi possível carregar as configurações (HTTP {res.status}).
      </Alert>
    );
  }
  const c: Configuracoes = await res.json();

  return (
    <div className="space-y-6">
      <header>
        <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted">Consultório</p>
        <h1 className="font-serif text-3xl font-semibold tracking-tight text-ink mt-1">Configurações</h1>
        <p className="text-sm text-ink-muted mt-1.5">
          Personalize seu perfil público, horários de expediente e condições de sessões. Cada aba é salva separadamente.
        </p>
      </header>

      <ConfiguracoesTabs c={c} />
    </div>
  );
}
