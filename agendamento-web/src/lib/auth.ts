import type { NextAuthOptions } from "next-auth";
import type { JWT } from "next-auth/jwt";
import GoogleProvider from "next-auth/providers/google";

// Renova um pouco antes de vencer para a API nunca receber um token que expira no meio da requisição
const MARGEM_RENOVACAO_MS = 5 * 60 * 1000;

// O id_token do Google (enviado à API .NET) vale 1h. Com o refresh token obtemos um novo sem pedir login.
async function renovarToken(token: JWT): Promise<JWT> {
  try {
    if (!token.refreshToken) throw new Error("Sem refresh token");

    const res = await fetch("https://oauth2.googleapis.com/token", {
      method: "POST",
      headers: { "Content-Type": "application/x-www-form-urlencoded" },
      body: new URLSearchParams({
        client_id: process.env.GOOGLE_CLIENT_ID as string,
        client_secret: process.env.GOOGLE_CLIENT_SECRET as string,
        grant_type: "refresh_token",
        refresh_token: token.refreshToken,
      }),
    });
    const dados = await res.json();
    if (!res.ok) throw dados;

    return {
      ...token,
      idToken: dados.id_token ?? token.idToken,
      expiraEm: Date.now() + dados.expires_in * 1000,
      // O Google só devolve um novo refresh token às vezes; senão mantém o atual
      refreshToken: dados.refresh_token ?? token.refreshToken,
      erro: undefined,
    };
  } catch (erro) {
    console.error("Falha ao renovar o token do Google", erro);
    return { ...token, erro: "RenovacaoFalhou" };
  }
}

// Compartilhado entre o route handler e getServerSession: sem ele os callbacks
// não rodam no servidor e session.idToken fica undefined
export const authOptions: NextAuthOptions = {
  pages: {
    signIn: "/entrar",
  },
  providers: [
    GoogleProvider({
      clientId: process.env.GOOGLE_CLIENT_ID as string,
      clientSecret: process.env.GOOGLE_CLIENT_SECRET as string,
      authorization: {
        params: {
          // offline + consent: o Google só entrega o refresh token (usado na renovação) com essas opções
          prompt: "consent",
          access_type: "offline",
          response_type: "code",
          // Só identificação: a agenda do psicólogo é lida pela API com a conta de serviço
          scope: "openid email profile"
        }
      }
    }),
  ],
  callbacks: {
    async jwt({ token, account }) {
      // Primeiro login: guarda os tokens e quando vencem
      if (account) {
        return {
          ...token,
          idToken: account.id_token, // JWT Token assinado pelo Google
          refreshToken: account.refresh_token,
          expiraEm: account.expires_at ? account.expires_at * 1000 : Date.now() + 3600 * 1000,
        };
      }

      if (token.expiraEm && Date.now() < token.expiraEm - MARGEM_RENOVACAO_MS)
        return token;

      return renovarToken(token);
    },
    async session({ session, token }) {
      // Expõe apenas o mínimo necessário ao cliente (nunca accessToken nem refreshToken)
      return {
        ...session,
        idToken: token.idToken, // O frontend enviará este JWT para a API .NET
        erro: token.erro,
      };
    },
  },
};
