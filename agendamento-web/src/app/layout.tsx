import type { Metadata } from "next";
import { Fraunces, Plus_Jakarta_Sans, Geist_Mono } from "next/font/google";
import "./globals.css";
import { NextAuthProvider } from "@/app/providers/NextAuthProvider";
import { ThemeProvider } from "@/app/providers/ThemeProvider";
import { Toaster } from "sonner";

const fraunces = Fraunces({
  variable: "--font-fraunces",
  subsets: ["latin"],
  axes: ["opsz"],
  display: "swap",
});

const plusJakarta = Plus_Jakarta_Sans({
  variable: "--font-plus-jakarta",
  subsets: ["latin"],
  display: "swap",
});

const geistMono = Geist_Mono({
  variable: "--font-geist-mono",
  subsets: ["latin"],
  display: "swap",
});

export const metadata: Metadata = {
  title: {
    default: "Consultório de Psicologia — Agendamento Online",
    template: "%s | Consultório de Psicologia",
  },
  description: "Agende sua consulta psicológica online com praticidade, acolhimento e segurança.",
};

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html
      lang="pt-BR"
      suppressHydrationWarning
      className={`${fraunces.variable} ${plusJakarta.variable} ${geistMono.variable} h-full antialiased`}
    >
      <body className="min-h-full flex flex-col bg-canvas text-ink font-sans selection:bg-brand-soft selection:text-ink transition-colors duration-200">
        <NextAuthProvider>
          <ThemeProvider>
            <Toaster
              position="top-center"
              richColors
              toastOptions={{
                className: "font-sans",
              }}
            />
            {children}
          </ThemeProvider>
        </NextAuthProvider>
      </body>
    </html>
  );
}
