import { apiAdmin, exigirAdmin } from "@/lib/admin";
import AdminNav from "./AdminNav";

export default async function AdminLayout({ children }: { children: React.ReactNode }) {
  const session = await exigirAdmin();
  const pendenciasAbertas = await contarPendencias();

  return (
    <div className="min-h-screen bg-canvas flex flex-col lg:flex-row">
      <a
        href="#conteudo"
        className="sr-only focus:not-sr-only focus:fixed focus:top-3 focus:left-3 focus:z-50 focus:rounded-xl focus:bg-brand focus:px-4 focus:py-2.5 focus:text-sm focus:font-medium focus:text-brand-fg focus:shadow-lg"
      >
        Pular para o conteúdo
      </a>

      <AdminNav pendenciasAbertas={pendenciasAbertas} emailAdmin={session.user?.email} />

      <main id="conteudo" className="flex-1 min-w-0 px-4 sm:px-6 lg:px-8 py-6 sm:py-8">
        <div className="mx-auto max-w-6xl">{children}</div>
      </main>
    </div>
  );
}

async function contarPendencias(): Promise<number> {
  try {
    const res = await apiAdmin("/api/admin/pendencias/contagem");
    return res.ok ? (await res.json()).abertas : 0;
  } catch {
    return 0;
  }
}
