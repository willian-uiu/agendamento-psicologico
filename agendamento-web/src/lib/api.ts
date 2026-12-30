export const API_URL = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5280";

// Chave pública do Mercado Pago para o Card Payment Brick (quando vazia, só Pix é exibido)
export const MERCADOPAGO_PUBLIC_KEY = (process.env.NEXT_PUBLIC_MERCADOPAGO_PUBLIC_KEY ?? "").trim();

// Foto opcional do profissional no hero (URL https:// ou caminho em /public, ex.: /images/perfil.webp)
export const PERFIL_FOTO_URL = (process.env.NEXT_PUBLIC_PERFIL_FOTO_URL ?? "").trim();

// Em Docker, chamadas server-side (Server Components / Server Actions) usam a rede interna (ex.: http://api:8080)
export const SERVER_API_URL = process.env.API_INTERNAL_URL || API_URL;

export const formatarMoeda = (valor: number) =>
  valor.toLocaleString("pt-BR", { style: "currency", currency: "BRL" });

// Formata no fuso do consultório para o servidor (Node) e o navegador exibirem o mesmo horário
export const formatarDataHora = (iso: string) =>
  new Date(iso).toLocaleString("pt-BR", {
    timeZone: "America/Sao_Paulo",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });

export const formatarData = (iso: string) =>
  new Date(iso).toLocaleDateString("pt-BR", { timeZone: "America/Sao_Paulo" });

export const formatarHora = (iso: string) =>
  new Date(iso).toLocaleTimeString("pt-BR", { timeZone: "America/Sao_Paulo", hour: "2-digit", minute: "2-digit" });
