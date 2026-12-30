import { SERVER_API_URL } from "@/lib/api";
import { verificarEhAdmin } from "@/lib/admin";
import AgendamentoClient, { type PerfilPsicologoPublico } from "@/app/AgendamentoClient";

async function obterPerfilPublico(): Promise<PerfilPsicologoPublico | null> {
  try {
    const res = await fetch(`${SERVER_API_URL}/api/psicologo/perfil`, {
      next: { revalidate: 60 },
    });
    return res.ok ? ((await res.json()) as PerfilPsicologoPublico) : null;
  } catch {
    return null;
  }
}

export default async function AgendamentoPage() {
  const [perfilInicial, ehAdmin] = await Promise.all([
    obterPerfilPublico(),
    verificarEhAdmin(),
  ]);

  return <AgendamentoClient perfilInicial={perfilInicial} ehAdmin={ehAdmin} />;
}
