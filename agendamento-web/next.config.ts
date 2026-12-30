import type { NextConfig } from "next";

const apiUrl = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5280";
// 'unsafe-eval' só é necessário no modo de desenvolvimento (recarregamento rápido do Next)
const scriptSrc =
  process.env.NODE_ENV === "development"
    ? "'self' 'unsafe-eval' 'unsafe-inline' https://sdk.mercadopago.com https://http2.mlstatic.com"
    : "'self' 'unsafe-inline' https://sdk.mercadopago.com https://http2.mlstatic.com";

const connectSrc = [
  "'self'",
  apiUrl,
  "https://viacep.com.br",
  "https://api.mercadopago.com",
  "https://api.mercadolibre.com",
  "https://events.mercadopago.com",
  "https://sdk.mercadopago.com",
  "https://http2.mlstatic.com",
  "https://api-static.mercadopago.com",
].join(" ");

const frameSrc =
  "'self' https://www.mercadopago.com https://www.mercadopago.com.br https://sdk.mercadopago.com https://*.mercadopago.com https://*.mercadopago.com.br";

const nextConfig: NextConfig = {
  output: "standalone",
  images: {
    // Foto do perfil do Google exibida no cabeçalho
    remotePatterns: [{ protocol: "https", hostname: "lh3.googleusercontent.com" }],
  },
  async headers() {
    const isProd = process.env.NODE_ENV === "production";
    return [
      {
        source: "/(.*)",
        headers: [
          {
            key: "Content-Security-Policy",
            value: `default-src 'self'; base-uri 'self'; form-action 'self'; object-src 'none'; connect-src ${connectSrc}; script-src ${scriptSrc}; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; frame-src ${frameSrc}; child-src ${frameSrc}; frame-ancestors 'none';`,
          },
          {
            key: "X-Content-Type-Options",
            value: "nosniff",
          },
          {
            key: "X-Frame-Options",
            value: "DENY",
          },
          {
            key: "Referrer-Policy",
            value: "strict-origin-when-cross-origin",
          },
          {
            key: "Permissions-Policy",
            value: 'camera=(), microphone=(), geolocation=(), payment=(self "https://sdk.mercadopago.com" "https://www.mercadopago.com.br")',
          },
          ...(isProd
            ? [
                {
                  key: "Strict-Transport-Security",
                  value: "max-age=63072000; includeSubDomains; preload",
                },
              ]
            : []),
        ],
      },
    ];
  },
};

export default nextConfig;
