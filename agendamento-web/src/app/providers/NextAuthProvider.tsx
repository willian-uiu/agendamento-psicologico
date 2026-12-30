"use client";

import { SessionProvider } from "next-auth/react";

// Rebusca a sessão periodicamente para o navegador receber o id_token renovado antes de ele vencer
export const NextAuthProvider = ({ children }: { children: React.ReactNode }) => {
    return <SessionProvider refetchInterval={5 * 60}>{children}</SessionProvider>;
};
