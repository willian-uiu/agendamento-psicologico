import Link from "next/link";
import { ChevronLeft, ChevronRight, Search, Users, X } from "lucide-react";
import { apiAdmin, exigirAdmin, type PacienteResumo } from "@/lib/admin";
import { formatarData, formatarMoeda } from "@/lib/api";
import { rotuloTipo } from "../ui";
import { Alert } from "@/components/ui/Alert";
import { Badge } from "@/components/ui/Badge";
import { Button, buttonClasses } from "@/components/ui/Button";
import { EmptyState } from "@/components/ui/EmptyState";
import { Input, Label, Select } from "@/components/ui/Input";

type Lista = { itens: PacienteResumo[]; total: number; pagina: number; tamanhoPagina: number };
type SearchParams = { busca?: string; tipo?: string; status?: string; pagina?: string };

const filtrosTipo = [
  { valor: "", rotulo: "Todos os tipos" },
  { valor: "Padrao", rotulo: "Padrão" },
  { valor: "Social", rotulo: "Social" },
];

const filtrosStatus = [
  { valor: "", rotulo: "Ativos e desativados" },
  { valor: "Ativos", rotulo: "Ativos" },
  { valor: "Desativados", rotulo: "Desativados" },
  { valor: "Excluidos", rotulo: "Excluídos (arquivados)" },
];

export default async function PacientesPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  await exigirAdmin();
  const params = await searchParams;
  const pagina = Math.max(1, Number(params.pagina) || 1);

  const query = new URLSearchParams();
  if (params.busca) query.set("busca", params.busca);
  if (params.tipo) query.set("tipo", params.tipo);
  if (params.status) query.set("status", params.status);

  const res = await apiAdmin(`/api/admin/pacientes?${query}&pagina=${pagina}&tamanhoPagina=20`);
  const lista: Lista | null = res.ok ? await res.json() : null;

  const totalPaginas = lista ? Math.max(1, Math.ceil(lista.total / lista.tamanhoPagina)) : 1;
  const hrefPagina = (p: number) =>
    `/admin/pacientes?${new URLSearchParams({ ...Object.fromEntries(query), pagina: String(p) })}`;
  const filtrando = Boolean(params.busca || params.tipo || params.status);

  return (
    <div className="space-y-6">
      <header>
        <p className="text-xs font-semibold uppercase tracking-widest text-ink-muted">Prontuários e condições</p>
        <h1 className="font-serif text-3xl font-semibold tracking-tight text-ink mt-1">Pacientes</h1>
        <p className="text-sm text-ink-muted mt-1.5">
          Gerencie modalidade (Padrão ou Social), valor individual, duração da sessão e evoluções clínicas.
        </p>
      </header>

      {/* Filtros GET (URL compartilhável e compatível com voltar) */}
      <form
        method="get"
        role="search"
        aria-label="Filtrar pacientes"
        className="rounded-2xl border border-line bg-surface p-4 sm:p-5 shadow-xs grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-[1fr_180px_180px_auto] gap-3 items-end"
      >
        <div>
          <Label htmlFor="busca">Buscar paciente</Label>
          <div className="relative">
            <Search
              className="h-4 w-4 text-ink-muted absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none"
              aria-hidden="true"
            />
            <Input
              id="busca"
              name="busca"
              type="search"
              defaultValue={params.busca}
              placeholder="Nome ou e-mail"
              className="pl-9"
            />
          </div>
        </div>

        <div>
          <Label htmlFor="tipo">Modalidade</Label>
          <Select id="tipo" name="tipo" defaultValue={params.tipo ?? ""}>
            {filtrosTipo.map((f) => (
              <option key={f.valor} value={f.valor}>
                {f.rotulo}
              </option>
            ))}
          </Select>
        </div>

        <div>
          <Label htmlFor="status">Situação</Label>
          <Select id="status" name="status" defaultValue={params.status ?? ""}>
            {filtrosStatus.map((f) => (
              <option key={f.valor} value={f.valor}>
                {f.rotulo}
              </option>
            ))}
          </Select>
        </div>

        <div className="flex gap-2">
          <Button type="submit" className="flex-1 sm:flex-none">
            Filtrar
          </Button>
          {filtrando && (
            <Link href="/admin/pacientes" className={buttonClasses({ variant: "secondary" })}>
              <X className="h-4 w-4" aria-hidden="true" />
              Limpar
            </Link>
          )}
        </div>
      </form>

      {!lista ? (
        <Alert variant="danger" title="Erro ao carregar pacientes">
          Não foi possível carregar a listagem (HTTP {res.status}). Verifique se a API está ativa e se sua conta é a de
          administrador.
        </Alert>
      ) : (
        <section
          aria-labelledby="lista-title"
          className="rounded-2xl border border-line bg-surface shadow-xs overflow-hidden"
        >
          <div className="px-5 sm:px-6 py-4 border-b border-line flex items-center justify-between gap-3">
            <h2 id="lista-title" className="font-serif text-lg font-semibold text-ink tabular-nums">
              {lista.total} {lista.total === 1 ? "paciente encontrado" : "pacientes encontrados"}
            </h2>
            {filtrando && <Badge variant="brand">Filtros ativos</Badge>}
          </div>

          {lista.itens.length === 0 ? (
            <div className="p-6">
              <EmptyState
                icon={<Users className="h-5 w-5" aria-hidden="true" />}
                title={filtrando ? "Nenhum paciente encontrado" : "Nenhum paciente cadastrado"}
                description={
                  filtrando
                    ? "Tente ajustar ou limpar os filtros de busca."
                    : "Os pacientes aparecerão aqui assim que concluírem o primeiro cadastro."
                }
                action={
                  filtrando ? (
                    <Link href="/admin/pacientes" className={buttonClasses({ variant: "secondary", size: "sm" })}>
                      Limpar filtros
                    </Link>
                  ) : undefined
                }
              />
            </div>
          ) : (
            <>
              {/* Cards empilhados no mobile (< md) */}
              <ul className="divide-y divide-line md:hidden">
                {lista.itens.map((p) => (
                  <li key={p.id} className="p-4 space-y-2.5">
                    <div className="flex items-start justify-between gap-2">
                      <div className="min-w-0">
                        <Link
                          href={`/admin/pacientes/${p.id}`}
                          className="font-semibold text-sm text-ink hover:underline block truncate"
                        >
                          {p.nome}
                        </Link>
                        <p className="text-xs text-ink-muted truncate">{p.email}</p>
                      </div>
                      <Badge variant={p.excluidoEm ? "amber" : p.ativo ? "sage" : "danger"}>
                            {p.excluidoEm ? "Excluído" : p.ativo ? "Ativo" : "Desativado"}
                          </Badge>
                    </div>
                    <div className="flex flex-wrap items-center gap-2 text-xs text-ink-muted tabular-nums">
                      <Badge variant={p.tipo === "Social" ? "brand" : "outline"}>{rotuloTipo(p.tipo)}</Badge>
                      <span className="font-semibold text-ink">{formatarMoeda(p.valorSessao)}</span>
                      <span aria-hidden="true">·</span>
                      <span>{p.duracaoMinutos} min</span>
                      <span aria-hidden="true">·</span>
                      <span>Última: {p.ultimaSessao ? formatarData(p.ultimaSessao) : "—"}</span>
                    </div>
                  </li>
                ))}
              </ul>

              {/* Tabela no desktop (>= md) */}
              <div className="hidden md:block overflow-x-auto">
                <table className="w-full text-left border-collapse text-sm">
                  <caption className="sr-only">Lista de pacientes</caption>
                  <thead>
                    <tr className="bg-surface-subtle/60 border-b border-line text-xs uppercase tracking-wide text-ink-muted">
                      <th scope="col" className="px-6 py-3 font-semibold">Paciente</th>
                      <th scope="col" className="px-6 py-3 font-semibold">Tipo</th>
                      <th scope="col" className="px-6 py-3 font-semibold text-right">Valor</th>
                      <th scope="col" className="px-6 py-3 font-semibold text-right">Duração</th>
                      <th scope="col" className="px-6 py-3 font-semibold">Última sessão</th>
                      <th scope="col" className="px-6 py-3 font-semibold">Situação</th>
                    </tr>
                  </thead>
                  <tbody>
                    {lista.itens.map((p) => (
                      <tr
                        key={p.id}
                        className="border-b border-line/60 last:border-none hover:bg-surface-subtle/40 transition-colors"
                      >
                        <td className="px-6 py-3.5">
                          <Link
                            href={`/admin/pacientes/${p.id}`}
                            className="font-semibold text-ink hover:text-ink-secondary underline-offset-4 hover:underline rounded focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                          >
                            {p.nome}
                          </Link>
                          <div className="text-xs text-ink-muted mt-0.5">{p.email}</div>
                        </td>
                        <td className="px-6 py-3.5">
                          <Badge variant={p.tipo === "Social" ? "brand" : "outline"}>{rotuloTipo(p.tipo)}</Badge>
                        </td>
                        <td className="px-6 py-3.5 text-right tabular-nums font-medium text-ink">
                          {formatarMoeda(p.valorSessao)}
                        </td>
                        <td className="px-6 py-3.5 text-right tabular-nums text-ink-secondary">
                          {p.duracaoMinutos} min
                        </td>
                        <td className="px-6 py-3.5 text-ink-muted tabular-nums">
                          {p.ultimaSessao ? formatarData(p.ultimaSessao) : "—"}
                        </td>
                        <td className="px-6 py-3.5">
                          <Badge variant={p.excluidoEm ? "amber" : p.ativo ? "sage" : "danger"}>
                            {p.excluidoEm ? "Excluído" : p.ativo ? "Ativo" : "Desativado"}
                          </Badge>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}

          {totalPaginas > 1 && (
            <nav
              aria-label="Paginação de pacientes"
              className="px-5 sm:px-6 py-4 border-t border-line flex items-center justify-between gap-3"
            >
              {pagina > 1 ? (
                <Link href={hrefPagina(pagina - 1)} className={buttonClasses({ variant: "secondary", size: "sm" })}>
                  <ChevronLeft className="h-4 w-4" aria-hidden="true" />
                  Anterior
                </Link>
              ) : (
                <span />
              )}
              <span className="text-xs sm:text-sm text-ink-muted tabular-nums" aria-current="page">
                Página <strong className="font-semibold text-ink">{pagina}</strong> de {totalPaginas}
              </span>
              {pagina < totalPaginas ? (
                <Link href={hrefPagina(pagina + 1)} className={buttonClasses({ variant: "secondary", size: "sm" })}>
                  Próxima
                  <ChevronRight className="h-4 w-4" aria-hidden="true" />
                </Link>
              ) : (
                <span />
              )}
            </nav>
          )}
        </section>
      )}
    </div>
  );
}
