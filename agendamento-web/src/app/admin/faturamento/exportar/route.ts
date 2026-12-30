import { NextRequest, NextResponse } from "next/server";
import { getServerSession } from "next-auth";
import { authOptions } from "@/lib/auth";
import { SERVER_API_URL } from "@/lib/api";

const PERIODOS_VALIDOS = new Set(["hoje", "semana", "mes", "ano", "personalizado"]);
const FORMATOS_VALIDOS = new Set(["xlsx", "csv"]);
const DATA_ISO_REGEX = /^\d{4}-\d{2}-\d{2}$/;

export async function GET(request: NextRequest) {
  const session = await getServerSession(authOptions);
  if (!session?.idToken) {
    return NextResponse.json({ erro: "Não autenticado." }, { status: 401 });
  }

  // Confirma permissão de admin com a mesma regra da API antes de repassar o download
  const checkAdmin = await fetch(`${SERVER_API_URL}/api/admin/me`, {
    headers: { Authorization: `Bearer ${session.idToken}` },
    cache: "no-store",
  });
  if (checkAdmin.status === 401) {
    return NextResponse.json({ erro: "Sessão expirada." }, { status: 401 });
  }
  if (!checkAdmin.ok) {
    return NextResponse.json({ erro: "Acesso negado." }, { status: 403 });
  }

  const sp = request.nextUrl.searchParams;
  const formato = (sp.get("formato") ?? "xlsx").trim().toLowerCase();
  if (!FORMATOS_VALIDOS.has(formato)) {
    return NextResponse.json({ erro: "Formato inválido. Use xlsx ou csv." }, { status: 400 });
  }

  const periodo = (sp.get("periodo") ?? "mes").trim().toLowerCase();
  if (!PERIODOS_VALIDOS.has(periodo)) {
    return NextResponse.json({ erro: "Período inválido." }, { status: 400 });
  }

  const params = new URLSearchParams({ periodo });
  if (periodo === "personalizado") {
    const inicio = (sp.get("inicio") ?? "").trim();
    const fim = (sp.get("fim") ?? "").trim();
    if (!DATA_ISO_REGEX.test(inicio) || !DATA_ISO_REGEX.test(fim) || inicio > fim) {
      return NextResponse.json({ erro: "Intervalo de datas inválido." }, { status: 400 });
    }
    params.set("inicio", inicio);
    params.set("fim", fim);
  }

  const endpointApi =
    formato === "csv" ? "/api/admin/faturamento/exportar-lote" : "/api/admin/faturamento/exportar";

  const res = await fetch(`${SERVER_API_URL}${endpointApi}?${params.toString()}`, {
    headers: { Authorization: `Bearer ${session.idToken}` },
    cache: "no-store",
  });

  if (!res.ok) {
    let mensagem = "Não foi possível gerar o arquivo do Receita Saúde.";
    try {
      const corpo = await res.json();
      if (typeof corpo?.detail === "string" && corpo.detail.trim()) {
        mensagem = corpo.detail;
      } else if (typeof corpo?.erro === "string" && corpo.erro.trim()) {
        mensagem = corpo.erro;
      }
    } catch {
      // resposta não JSON
    }
    return NextResponse.json(
      { erro: mensagem },
      { status: res.status >= 400 && res.status < 600 ? res.status : 502 }
    );
  }

  const bytes = await res.arrayBuffer();
  const contentType =
    formato === "csv"
      ? "text/csv; charset=iso-8859-1"
      : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
  const nomeFallback = formato === "csv" ? "lote-receita-saude.csv" : "receita-saude.xlsx";
  const contentDisposition =
    res.headers.get("content-disposition") ?? `attachment; filename="${nomeFallback}"`;

  return new NextResponse(bytes, {
    status: 200,
    headers: {
      "Content-Type": contentType,
      "Content-Disposition": contentDisposition,
      "Cache-Control": "no-store",
      "X-Content-Type-Options": "nosniff",
    },
  });
}
