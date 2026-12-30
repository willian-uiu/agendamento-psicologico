import "next-auth";
import "next-auth/jwt";

declare module "next-auth" {
  interface Session {
    idToken?: string
    // "RenovacaoFalhou" quando o refresh token não funcionou: a interface pede novo login
    erro?: "RenovacaoFalhou"
  }
}

declare module "next-auth/jwt" {
  interface JWT {
    idToken?: string
    refreshToken?: string
    expiraEm?: number
    erro?: "RenovacaoFalhou"
  }
}
