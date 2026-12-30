"use client";

import { useState, useTransition } from "react";
import {
  BarChart3,
  CalendarRange,
  ChevronDown,
  Download,
  FileSpreadsheet,
  Info,
  ReceiptText,
  Table2,
  TrendingUp,
  Wallet,
} from "lucide-react";
import { toast } from "sonner";
import { FaturamentoResumo, PeriodoFaturamento, PontoFaturamento } from "@/lib/admin";
import { formatarMoeda } from "@/lib/api";
import { consultarFaturamento } from "./actions";
import { Button, buttonClasses } from "@/components/ui/Button";
import { Alert } from "@/components/ui/Alert";
import { EmptyState } from "@/components/ui/EmptyState";
import { Input, Label } from "@/components/ui/Input";
import { cn } from "@/lib/cn";

const OPCOES_PERIODO: { id: PeriodoFaturamento; rotulo: string }[] = [
  { id: "hoje", rotulo: "Hoje" },
  { id: "semana", rotulo: "Semana" },
  { id: "mes", rotulo: "Mês" },
  { id: "ano", rotulo: "Ano" },
  { id: "personalizado", rotulo: "Personalizado" },
];

function formatarDataIsoBr(iso: string): string {
  const [ano, mes, dia] = iso.split("-");
  if (!ano || !mes || !dia) return iso;
  return `${dia}/${mes}/${ano}`;
}

function formatarDetalhePonto(ponto: PontoFaturamento, granularidade: FaturamentoResumo["granularidade"]): string {
  if (granularidade === "hora") return `${ponto.chave}:00 – ${ponto.chave}:59`;
  if (granularidade === "dia") return formatarDataIsoBr(ponto.chave);
  return ponto.rotulo;
}

export function PainelFaturamento({ inicial }: { inicial: FaturamentoResumo }) {
  const [dados, setDados] = useState<FaturamentoResumo>(inicial);
  const [periodoSelecionado, setPeriodoSelecionado] = useState<PeriodoFaturamento>(inicial.periodo);
  const [inicioPersonalizado, setInicioPersonalizado] = useState<string>(inicial.dataInicio);
  const [fimPersonalizado, setFimPersonalizado] = useState<string>(inicial.dataFim);
  const [erro, setErro] = useState<string | null>(null);
  const [pontoAtivo, setPontoAtivo] = useState<PontoFaturamento | null>(null);
  const [modoGrafico, setModoGrafico] = useState<"grafico" | "tabela">("grafico");
  const [mostrarDetalhes, setMostrarDetalhes] = useState<boolean>(false);
  const [exportandoCsv, setExportandoCsv] = useState<boolean>(false);
  const [carregando, iniciarTransicao] = useTransition();

  function selecionarPeriodo(periodo: PeriodoFaturamento) {
    setPeriodoSelecionado(periodo);
    setErro(null);

    if (periodo === "personalizado") {
      setInicioPersonalizado(dados.dataInicio);
      setFimPersonalizado(dados.dataFim);
      return;
    }

    iniciarTransicao(async () => {
      const res = await consultarFaturamento(periodo);
      if (!res.ok) {
        setErro(res.erro);
        toast.error("Erro ao consultar faturamento", { description: res.erro });
        return;
      }
      setDados(res.dados);
      setPontoAtivo(null);
    });
  }

  function aplicarPersonalizado(e: React.FormEvent) {
    e.preventDefault();
    setErro(null);

    if (!inicioPersonalizado || !fimPersonalizado) {
      setErro("Informe a data inicial e a data final.");
      return;
    }
    if (inicioPersonalizado > fimPersonalizado) {
      setErro("A data inicial não pode ser maior que a data final.");
      return;
    }

    iniciarTransicao(async () => {
      const res = await consultarFaturamento("personalizado", inicioPersonalizado, fimPersonalizado);
      if (!res.ok) {
        setErro(res.erro);
        toast.error("Erro ao consultar período", { description: res.erro });
        return;
      }
      setDados(res.dados);
      setPontoAtivo(null);
    });
  }

  const maxValor = dados.serie.reduce((maior, p) => (p.valor > maior ? p.valor : maior), 0);
  const passoRotulo = dados.serie.length > 24 ? 3 : dados.serie.length > 14 ? 2 : 1;
  const rotuloIntervalo =
    dados.dataInicio === dados.dataFim
      ? formatarDataIsoBr(dados.dataInicio)
      : `${formatarDataIsoBr(dados.dataInicio)} a ${formatarDataIsoBr(dados.dataFim)}`;

  const detalhes = dados.detalhes ?? [];
  const paramsExportacao = new URLSearchParams({ periodo: dados.periodo });
  if (dados.periodo === "personalizado") {
    paramsExportacao.set("inicio", dados.dataInicio);
    paramsExportacao.set("fim", dados.dataFim);
  }
  const urlExportacaoXlsx = `/admin/faturamento/exportar?formato=xlsx&${paramsExportacao.toString()}`;
  const urlExportacaoCsv = `/admin/faturamento/exportar?formato=csv&${paramsExportacao.toString()}`;

  async function baixarLoteCsv() {
    setErro(null);
    setExportandoCsv(true);
    try {
      const res = await fetch(urlExportacaoCsv, { cache: "no-store" });
      if (!res.ok) {
        let mensagem = "Não foi possível gerar o lote CSV do Receita Saúde.";
        try {
          const corpo = await res.json();
          if (typeof corpo?.erro === "string" && corpo.erro.trim()) {
            mensagem = corpo.erro;
          }
        } catch {
          // resposta não JSON
        }
        setErro(mensagem);
        toast.error("Falha na exportação CSV", { description: mensagem });
        return;
      }

      const blob = await res.blob();
      const disposition = res.headers.get("content-disposition") ?? "";
      const matchNome = disposition.match(/filename="?([^";]+)"?/i);
      const nomeArquivo = matchNome?.[1] ?? `lote-receita-saude-${dados.dataInicio}.csv`;

      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = nomeArquivo;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
      toast.success("Lote Receita Saúde (.csv) baixado");
    } catch {
      const msg = "Falha de conexão ao baixar o lote CSV do Receita Saúde.";
      setErro(msg);
      toast.error("Falha na exportação", { description: msg });
    } finally {
      setExportandoCsv(false);
    }
  }

  // Dimensões do gráfico SVG responsivo
  const svgLargura = 760;
  const svgAltura = 230;
  const padEsq = 58;
  const padDir = 16;
  const padTopo = 18;
  const padBase = 34;
  const areaLargura = svgLargura - padEsq - padDir;
  const areaAltura = svgAltura - padTopo - padBase;
  const qtdPontos = Math.max(1, dados.serie.length);
  const passoX = areaLargura / qtdPontos;
  const larguraBarra = Math.max(8, Math.min(34, passoX * 0.62));
  const niveisGrade = [0, 0.25, 0.5, 0.75, 1];

  return (
    <div className="space-y-6">
      {/* Barra de filtro de período */}
      <div className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-5">
        <div className="flex flex-col md:flex-row md:items-center md:justify-between gap-4">
          <div className="flex items-center gap-2.5 text-sm text-ink-muted">
            <CalendarRange className="h-4 w-4 text-ink-secondary shrink-0" aria-hidden="true" />
            <span>
              Período exibido: <strong className="font-semibold text-ink tabular-nums">{rotuloIntervalo}</strong>
            </span>
          </div>

          <div
            role="group"
            aria-label="Filtrar período de faturamento"
            className="inline-flex flex-wrap gap-1 rounded-xl border border-line bg-surface-subtle p-1"
          >
            {OPCOES_PERIODO.map((opcao) => {
              const ativo = periodoSelecionado === opcao.id;
              return (
                <button
                  key={opcao.id}
                  type="button"
                  disabled={carregando}
                  aria-pressed={ativo}
                  onClick={() => selecionarPeriodo(opcao.id)}
                  className={cn(
                    "px-3 py-1.5 rounded-lg text-sm font-medium transition-all cursor-pointer",
                    "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
                    ativo
                      ? "bg-surface text-ink shadow-xs"
                      : "text-ink-secondary hover:text-ink"
                  )}
                >
                  {opcao.rotulo}
                </button>
              );
            })}
          </div>
        </div>

        {periodoSelecionado === "personalizado" && (
          <form
            onSubmit={aplicarPersonalizado}
            className="flex flex-col sm:flex-row sm:items-end gap-3 p-4 rounded-xl bg-surface-subtle/60 border border-line"
          >
            <div className="flex-1 min-w-[150px]">
              <Label htmlFor="fat-inicio">Data inicial</Label>
              <Input
                id="fat-inicio"
                type="date"
                value={inicioPersonalizado}
                onChange={(e) => setInicioPersonalizado(e.target.value)}
                required
              />
            </div>
            <div className="flex-1 min-w-[150px]">
              <Label htmlFor="fat-fim">Data final</Label>
              <Input
                id="fat-fim"
                type="date"
                value={fimPersonalizado}
                onChange={(e) => setFimPersonalizado(e.target.value)}
                required
              />
            </div>
            <Button type="submit" disabled={carregando} className="w-full sm:w-auto">
              {carregando ? "Consultando..." : "Aplicar período"}
            </Button>
          </form>
        )}

        {erro && <Alert variant="danger">{erro}</Alert>}

        {/* KPIs do período */}
        <div
          className={cn(
            "grid grid-cols-1 sm:grid-cols-3 gap-4 transition-opacity",
            carregando ? "opacity-60" : "opacity-100"
          )}
        >
          <div className="p-5 rounded-2xl bg-sage-soft/80 border border-sage-border space-y-1.5">
            <p className="text-xs font-semibold uppercase tracking-wide text-sage-text flex items-center justify-between">
              <span>Total faturado</span>
              <Wallet className="h-4 w-4" aria-hidden="true" />
            </p>
            <p className="font-serif text-3xl font-semibold text-sage-text tabular-nums">
              {formatarMoeda(dados.total)}
            </p>
          </div>

          <div className="p-5 rounded-2xl bg-surface-subtle/60 border border-line space-y-1.5">
            <p className="text-xs font-semibold uppercase tracking-wide text-ink-muted flex items-center justify-between">
              <span>Sessões pagas</span>
              <ReceiptText className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
            </p>
            <p className="font-serif text-3xl font-semibold text-ink tabular-nums">
              {dados.quantidadeSessoesPagas}
            </p>
          </div>

          <div className="p-5 rounded-2xl bg-surface-subtle/60 border border-line space-y-1.5">
            <p className="text-xs font-semibold uppercase tracking-wide text-ink-muted flex items-center justify-between">
              <span>Ticket médio</span>
              <TrendingUp className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
            </p>
            <p className="font-serif text-3xl font-semibold text-ink tabular-nums">
              {formatarMoeda(dados.ticketMedio)}
            </p>
          </div>
        </div>

        {/* Gráfico SVG acessível + alternância para tabela */}
        <div className={cn("space-y-3 pt-2 transition-opacity", carregando ? "opacity-60" : "opacity-100")}>
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-2">
            <div>
              <h2 className="font-serif text-lg font-semibold text-ink">
                Evolução por {dados.granularidade === "hora" ? "horário" : dados.granularidade === "dia" ? "dia" : "mês"}
              </h2>
              <p aria-live="polite" className="text-xs text-ink-muted min-h-[1.1rem] mt-0.5 tabular-nums">
                {pontoAtivo ? (
                  <>
                    <strong className="font-semibold text-ink">
                      {formatarDetalhePonto(pontoAtivo, dados.granularidade)}:
                    </strong>{" "}
                    {formatarMoeda(pontoAtivo.valor)} ({pontoAtivo.quantidade}{" "}
                    {pontoAtivo.quantidade === 1 ? "sessão" : "sessões"})
                  </>
                ) : maxValor > 0 ? (
                  "Passe o mouse ou clique em uma coluna para inspecionar — ou alterne para tabela."
                ) : null}
              </p>
            </div>

            {maxValor > 0 && (
              <div className="inline-flex items-center gap-1 rounded-xl border border-line bg-surface-subtle p-1 self-start sm:self-auto">
                <button
                  type="button"
                  aria-pressed={modoGrafico === "grafico"}
                  onClick={() => setModoGrafico("grafico")}
                  className={cn(
                    "inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-medium transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
                    modoGrafico === "grafico" ? "bg-surface text-ink shadow-xs" : "text-ink-secondary hover:text-ink"
                  )}
                >
                  <BarChart3 className="h-3.5 w-3.5" aria-hidden="true" />
                  Gráfico
                </button>
                <button
                  type="button"
                  aria-pressed={modoGrafico === "tabela"}
                  onClick={() => setModoGrafico("tabela")}
                  className={cn(
                    "inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-medium transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring",
                    modoGrafico === "tabela" ? "bg-surface text-ink shadow-xs" : "text-ink-secondary hover:text-ink"
                  )}
                >
                  <Table2 className="h-3.5 w-3.5" aria-hidden="true" />
                  Tabela
                </button>
              </div>
            )}
          </div>

          {maxValor === 0 ? (
            <EmptyState
              icon={<BarChart3 className="h-5 w-5" aria-hidden="true" />}
              title="Sem faturamento neste período"
              description="Nenhum agendamento pago foi registrado no intervalo selecionado."
              className="py-8"
            />
          ) : modoGrafico === "grafico" ? (
            <div className="rounded-2xl border border-line bg-surface-subtle/40 p-3 sm:p-4 overflow-x-auto">
              <svg
                viewBox={`0 0 ${svgLargura} ${svgAltura}`}
                role="img"
                aria-label={`Gráfico de barras do faturamento entre ${rotuloIntervalo}. Total de ${formatarMoeda(dados.total)} em ${dados.quantidadeSessoesPagas} sessões pagas.`}
                className="w-full min-w-[460px] h-auto select-none"
                onMouseLeave={() => setPontoAtivo(null)}
              >
                {/* Linhas horizontais de referência e eixo Y */}
                {niveisGrade.map((nivel) => {
                  const y = padTopo + areaAltura * (1 - nivel);
                  const valorNivel = maxValor * nivel;
                  return (
                    <g key={nivel}>
                      <line
                        x1={padEsq}
                        y1={y}
                        x2={svgLargura - padDir}
                        y2={y}
                        stroke="currentColor"
                        className="text-line"
                        strokeDasharray={nivel === 0 ? undefined : "3 3"}
                        strokeWidth={1}
                      />
                      <text
                        x={padEsq - 8}
                        y={y + 4}
                        textAnchor="end"
                        className="fill-ink-muted text-[10px] tabular-nums"
                      >
                        {valorNivel === 0 ? "R$ 0" : `R$ ${Math.round(valorNivel)}`}
                      </text>
                    </g>
                  );
                })}

                {/* Barras */}
                {dados.serie.map((ponto, idx) => {
                  const cx = padEsq + idx * passoX + passoX / 2;
                  const xBarra = cx - larguraBarra / 2;
                  const alturaBarra =
                    ponto.valor > 0 ? Math.max(4, (ponto.valor / maxValor) * areaAltura) : 0;
                  const yBarra = padTopo + areaAltura - alturaBarra;
                  const selecionada = pontoAtivo?.chave === ponto.chave;
                  const mostrarRotulo =
                    passoRotulo === 1 || idx % passoRotulo === 0 || idx === dados.serie.length - 1;

                  return (
                    <g
                      key={ponto.chave}
                      className="cursor-pointer"
                      onMouseEnter={() => setPontoAtivo(ponto)}
                      onClick={() => setPontoAtivo(ponto)}
                    >
                      {/* Área de clique generosa na coluna */}
                      <rect
                        x={padEsq + idx * passoX}
                        y={padTopo}
                        width={passoX}
                        height={areaAltura + padBase}
                        fill="transparent"
                      />
                      {ponto.valor > 0 ? (
                        <rect
                          x={xBarra}
                          y={yBarra}
                          width={larguraBarra}
                          height={alturaBarra}
                          rx={5}
                          className={cn(
                            "transition-opacity duration-150",
                            selecionada ? "fill-sage opacity-100" : "fill-sage opacity-75 hover:opacity-100"
                          )}
                        />
                      ) : (
                        <rect
                          x={xBarra}
                          y={padTopo + areaAltura - 2}
                          width={larguraBarra}
                          height={2}
                          rx={1}
                          className="fill-line-strong/40"
                        />
                      )}
                      {mostrarRotulo && (
                        <text
                          x={cx}
                          y={svgAltura - 10}
                          textAnchor="middle"
                          className={cn(
                            "text-[10px] tabular-nums",
                            selecionada ? "fill-ink font-semibold" : "fill-ink-muted"
                          )}
                        >
                          {ponto.rotulo}
                        </text>
                      )}
                    </g>
                  );
                })}
              </svg>
            </div>
          ) : (
            <div className="overflow-x-auto rounded-2xl border border-line">
              <table className="w-full text-left text-sm border-collapse">
                <thead>
                  <tr className="bg-surface-subtle border-b border-line text-xs uppercase tracking-wide text-ink-muted">
                    <th scope="col" className="px-4 py-2.5 font-semibold">Referência</th>
                    <th scope="col" className="px-4 py-2.5 font-semibold text-right">Sessões</th>
                    <th scope="col" className="px-4 py-2.5 font-semibold text-right">Valor</th>
                  </tr>
                </thead>
                <tbody>
                  {dados.serie
                    .filter((p) => p.valor > 0 || p.quantidade > 0)
                    .map((ponto) => (
                      <tr key={ponto.chave} className="border-b border-line/60 last:border-none">
                        <td className="px-4 py-2.5 font-medium text-ink">
                          {formatarDetalhePonto(ponto, dados.granularidade)}
                        </td>
                        <td className="px-4 py-2.5 text-right text-ink-muted tabular-nums">
                          {ponto.quantidade}
                        </td>
                        <td className="px-4 py-2.5 text-right font-semibold text-ink tabular-nums">
                          {formatarMoeda(ponto.valor)}
                        </td>
                      </tr>
                    ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>

      {/* Receita Saúde e Exportações */}
      <section
        aria-labelledby="receita-saude-titulo"
        className="rounded-2xl border border-line bg-surface p-5 sm:p-6 shadow-xs space-y-5"
      >
        <div className="flex flex-col lg:flex-row lg:items-center lg:justify-between gap-4">
          <div>
            <h2 id="receita-saude-titulo" className="font-serif text-xl font-semibold text-ink">
              Receita Saúde e Exportação Fiscal
            </h2>
            <p className="text-sm text-ink-muted mt-0.5">
              Nome completo, CPF, data do pagamento e valor das sessões pagas no período.
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="secondary"
              size="sm"
              disabled={carregando}
              aria-expanded={mostrarDetalhes}
              onClick={() => setMostrarDetalhes((v) => !v)}
            >
              <ChevronDown
                className={cn("h-4 w-4 transition-transform", mostrarDetalhes && "rotate-180")}
                aria-hidden="true"
              />
              {mostrarDetalhes ? "Ocultar lista" : `Ver lançamentos (${detalhes.length})`}
            </Button>

            <Button
              variant="sage"
              size="sm"
              disabled={carregando || exportandoCsv || detalhes.length === 0}
              onClick={baixarLoteCsv}
            >
              <Download className="h-4 w-4" aria-hidden="true" />
              {exportandoCsv ? "Gerando CSV..." : "Lote Receita Saúde (.csv)"}
            </Button>

            {detalhes.length > 0 ? (
              <a
                href={urlExportacaoXlsx}
                download
                className={buttonClasses({ variant: "secondary", size: "sm" })}
              >
                <FileSpreadsheet className="h-4 w-4" aria-hidden="true" />
                Planilha (.xlsx)
              </a>
            ) : (
              <Button variant="secondary" size="sm" disabled>
                <FileSpreadsheet className="h-4 w-4" aria-hidden="true" />
                Planilha (.xlsx)
              </Button>
            )}
          </div>
        </div>

        {mostrarDetalhes &&
          (detalhes.length === 0 ? (
            <EmptyState
              title="Nenhum lançamento neste período"
              description="Altere o filtro acima para visualizar pagamentos de outro intervalo."
              className="py-6"
            />
          ) : (
            <>
              {/* Cards no mobile */}
              <ul className="space-y-2.5 md:hidden">
                {detalhes.map((item) => (
                  <li
                    key={item.consultaId}
                    className="rounded-xl border border-line bg-surface-subtle/50 p-3.5 space-y-1.5"
                  >
                    <div className="flex items-start justify-between gap-2">
                      <p className="font-semibold text-sm text-ink">{item.nomeCompleto}</p>
                      <span className="font-semibold text-sm text-sage-text tabular-nums shrink-0">
                        {formatarMoeda(item.valor)}
                      </span>
                    </div>
                    <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-ink-muted tabular-nums">
                      <span>CPF: {item.cpf || "—"}</span>
                      <span>Pago em: {item.dataPagamento || item.data}</span>
                    </div>
                  </li>
                ))}
              </ul>

              {/* Tabela no desktop */}
              <div className="hidden md:block overflow-x-auto rounded-2xl border border-line">
                <table className="w-full text-left text-sm border-collapse">
                  <thead>
                    <tr className="bg-surface-subtle border-b border-line text-xs uppercase tracking-wide text-ink-muted">
                      <th scope="col" className="px-4 py-3 font-semibold">Nome completo</th>
                      <th scope="col" className="px-4 py-3 font-semibold">CPF</th>
                      <th scope="col" className="px-4 py-3 font-semibold">Data pagamento</th>
                      <th scope="col" className="px-4 py-3 font-semibold text-right">Valor</th>
                    </tr>
                  </thead>
                  <tbody>
                    {detalhes.map((item) => (
                      <tr key={item.consultaId} className="border-b border-line/60 last:border-none">
                        <td className="px-4 py-3 font-medium text-ink">{item.nomeCompleto}</td>
                        <td className="px-4 py-3 tabular-nums text-ink-muted">{item.cpf || "—"}</td>
                        <td className="px-4 py-3 tabular-nums text-ink-muted">
                          <span>{item.dataPagamento || item.data}</span>
                          {item.dataPagamento && item.dataPagamento !== item.data && (
                            <span className="block text-xs text-ink-muted/80">Sessão: {item.data}</span>
                          )}
                        </td>
                        <td className="px-4 py-3 text-right tabular-nums font-semibold text-ink">
                          {formatarMoeda(item.valor)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr className="bg-surface-subtle border-t border-line font-semibold">
                      <td className="px-4 py-3 text-ink" colSpan={2}>Total</td>
                      <td className="px-4 py-3 text-xs text-ink-muted tabular-nums">
                        {detalhes.length} {detalhes.length === 1 ? "sessão" : "sessões"}
                      </td>
                      <td className="px-4 py-3 text-right tabular-nums text-sage-text">
                        {formatarMoeda(dados.total)}
                      </td>
                    </tr>
                  </tfoot>
                </table>
              </div>
            </>
          ))}

        {/* Guia passo a passo Carnê-Leão */}
        <details className="group rounded-2xl border border-line bg-surface-subtle/50 p-4 text-xs">
          <summary className="flex cursor-pointer list-none items-center justify-between gap-2 font-semibold text-ink focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring rounded">
            <span className="inline-flex items-center gap-2">
              <Info className="h-4 w-4 text-ink-secondary shrink-0" aria-hidden="true" />
              Como importar o lote (.csv) no Carnê-Leão Web / Receita Saúde
            </span>
            <ChevronDown
              className="h-4 w-4 text-ink-muted transition-transform group-open:rotate-180 shrink-0"
              aria-hidden="true"
            />
          </summary>
          <ol className="mt-3 list-decimal pl-5 space-y-1.5 text-ink-muted leading-relaxed">
            <li>
              Acesse o <strong className="text-ink">e-CAC</strong> (conta gov.br Prata ou Ouro) e abra o{" "}
              <strong className="text-ink">Carnê-Leão Web</strong>.
            </li>
            <li>
              No menu, vá em <strong className="text-ink">Escrituração → Importar Escrituração</strong>.
            </li>
            <li>
              Envie o arquivo <code className="font-mono text-ink">.csv</code> exportado acima (layout oficial, código
              255 Psicólogo, sem cabeçalho), clique em <strong className="text-ink">Analisar Arquivo</strong> e confirme.
            </li>
          </ol>
        </details>
      </section>
    </div>
  );
}
