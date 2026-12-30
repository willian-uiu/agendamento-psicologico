"use client";

import { useState } from "react";
import { signIn } from "next-auth/react";
import { Loader2 } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { GoogleIcon } from "@/components/ui/GoogleIcon";

export function BotaoEntrarGoogle({ callbackUrl }: { callbackUrl: string }) {
  const [entrando, setEntrando] = useState(false);

  const handleClick = async () => {
    setEntrando(true);
    await signIn("google", { callbackUrl });
  };

  return (
    <Button
      size="lg"
      variant="primary"
      className="w-full"
      disabled={entrando}
      onClick={handleClick}
    >
      {entrando ? (
        <>
          <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
          Conectando ao Google...
        </>
      ) : (
        <>
          <span className="flex h-6 w-6 items-center justify-center rounded-full bg-white">
            <GoogleIcon className="h-3.5 w-3.5" />
          </span>
          Continuar com Google
        </>
      )}
    </Button>
  );
}
