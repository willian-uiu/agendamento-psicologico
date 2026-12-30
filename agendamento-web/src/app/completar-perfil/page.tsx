"use client";

import { useEffect, useState } from "react";
import { signOut, useSession } from "next-auth/react";
import { useRouter } from "next/navigation";
import Image from "next/image";
import Link from "next/link";
import {
  CheckCircle2,
  ExternalLink,
  HeartHandshake,
  Loader2,
  LogOut,
  MapPin,
  ShieldCheck,
  UserRound,
} from "lucide-react";
import { toast } from "sonner";
import { API_URL } from "@/lib/api";
import ThemeToggle from "@/app/components/ThemeToggle";
import { BrandMark } from "@/components/ui/BrandMark";
import { Button } from "@/components/ui/Button";
import { Input, Label } from "@/components/ui/Input";
import { Alert } from "@/components/ui/Alert";
import { Skeleton } from "@/components/ui/Skeleton";

export default function CompletarPerfil() {
  const { data: session, status } = useSession();
  const router = useRouter();
  const [loading, setLoading] = useState(false);
  const [erro, setErro] = useState("");
  const [statusCep, setStatusCep] = useState<"idle" | "buscando" | "encontrado" | "erro">("idle");
  const [mensagemCep, setMensagemCep] = useState("");

  const [formData, setFormData] = useState({
    cpf: "",
    telefoneWhatsApp: "",
    dataNascimento: "",
    cep: "",
    logradouro: "",
    numero: "",
    bairro: "",
    cidade: "",
    uf: "",
    nomeContatoEmergencia: "",
    numeroContatoEmergencia: "",
    aceiteTermos: false,
  });

  const formatCPF = (val: string) =>
    val
      .replace(/\D/g, "")
      .replace(/(\d{3})(\d)/, "$1.$2")
      .replace(/(\d{3})(\d)/, "$1.$2")
      .replace(/(\d{3})(\d{1,2})/, "$1-$2")
      .replace(/(-\d{2})\d+?$/, "$1");

  const formatPhone = (val: string) =>
    val
      .replace(/\D/g, "")
      .replace(/(\d{2})(\d)/, "($1) $2")
      .replace(/(\d{4,5})(\d{4})/, "$1-$2")
      .replace(/(-\d{4})\d+?$/, "$1");

  const formatCEP = (val: string) =>
    val
      .replace(/\D/g, "")
      .replace(/(\d{5})(\d)/, "$1-$2")
      .replace(/(-\d{3})\d+?$/, "$1");

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    let formattedValue = value;

    if (name === "cpf") formattedValue = formatCPF(value);
    if (name === "telefoneWhatsApp" || name === "numeroContatoEmergencia") formattedValue = formatPhone(value);
    if (name === "cep") {
      formattedValue = formatCEP(value);
      setStatusCep("idle");
      setMensagemCep("");
    }
    if (name === "uf") formattedValue = value.toUpperCase().slice(0, 2);

    setFormData((prev) => ({ ...prev, [name]: formattedValue }));
  };

  const handleCepBlur = async () => {
    const cleanCep = formData.cep.replace(/\D/g, "");
    if (cleanCep.length !== 8) return;

    setStatusCep("buscando");
    setMensagemCep("");
    try {
      const res = await fetch(`https://viacep.com.br/ws/${cleanCep}/json/`);
      const data = await res.json();
      if (!data.erro) {
        setFormData((prev) => ({
          ...prev,
          logradouro: data.logradouro || "",
          bairro: data.bairro || "",
          cidade: data.localidade || "",
          uf: data.uf || "",
          numero: "",
        }));
        setStatusCep("encontrado");
        setMensagemCep("Endereço preenchido automaticamente. Informe o número.");
      } else {
        setStatusCep("erro");
        setMensagemCep("CEP não encontrado. Preencha o endereço manualmente.");
      }
    } catch {
      setStatusCep("erro");
      setMensagemCep("Não foi possível consultar o CEP. Preencha manualmente.");
    }
  };

  useEffect(() => {
    if (status === "unauthenticated") {
      router.push("/entrar?callbackUrl=/completar-perfil");
    }
  }, [status, router]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!session?.idToken) return;

    setLoading(true);
    setErro("");

    const enderecoFormatado = `${formData.logradouro}, ${formData.numero}, ${formData.bairro}, ${formData.cidade} - ${formData.uf}`;

    try {
      const res = await fetch(`${API_URL}/api/pacientes/completar`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${session.idToken}`,
        },
        body: JSON.stringify({
          cpf: formData.cpf,
          telefoneWhatsApp: formData.telefoneWhatsApp,
          dataNascimento: new Date(formData.dataNascimento).toISOString(),
          cep: formData.cep,
          enderecoCompleto: enderecoFormatado,
          nomeContatoEmergencia: formData.nomeContatoEmergencia,
          numeroContatoEmergencia: formData.numeroContatoEmergencia,
          aceiteTermos: formData.aceiteTermos,
        }),
      });

      if (res.ok) {
        toast.success("Cadastro concluído!", {
          description: "Agora você já pode escolher seus horários e agendar.",
        });
        router.push("/");
      } else {
        const errorData = await res.json().catch(() => null);
        setErro(errorData?.detail || errorData?.title || "Ocorreu um erro ao salvar seu perfil.");
      }
    } catch {
      setErro("Falha na conexão com o servidor.");
    } finally {
      setLoading(false);
    }
  };

  if (status === "loading") {
    return (
      <div className="min-h-screen bg-canvas flex items-center justify-center p-6">
        <div className="w-full max-w-2xl rounded-3xl border border-line bg-surface p-8 space-y-5">
          <Skeleton className="h-8 w-64" />
          <Skeleton className="h-4 w-96 max-w-full" />
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 pt-4">
            <Skeleton className="h-12" />
            <Skeleton className="h-12" />
            <Skeleton className="h-12 sm:col-span-2" />
          </div>
        </div>
      </div>
    );
  }

  if (status === "unauthenticated") return null;

  return (
    <div className="min-h-screen bg-canvas flex flex-col">
      <header className="border-b border-line bg-surface/90 backdrop-blur-md">
        <div className="mx-auto flex max-w-3xl items-center justify-between gap-3 px-4 sm:px-6 py-3.5">
          <Link
            href="/"
            className="rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            <BrandMark compacto titulo="Cadastro de Paciente" subtitulo="Primeiro acesso" />
          </Link>
          <ThemeToggle />
        </div>
      </header>

      <main className="mx-auto w-full max-w-3xl flex-1 px-4 sm:px-6 py-8 sm:py-10 space-y-6">
        {/* Conta Google conectada */}
        {session?.user && (
          <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-line bg-surface px-4 py-3 shadow-xs">
            <div className="flex items-center gap-3 min-w-0">
              {session.user.image && (
                <Image
                  src={session.user.image}
                  alt=""
                  width={36}
                  height={36}
                  className="h-9 w-9 rounded-full border border-line object-cover shrink-0"
                />
              )}
              <div className="min-w-0">
                <p className="text-sm font-semibold text-ink truncate">{session.user.name}</p>
                <p className="text-xs text-ink-muted truncate">{session.user.email}</p>
              </div>
            </div>
            <Button
              variant="ghost"
              size="sm"
              onClick={() => signOut({ callbackUrl: "/entrar" })}
              className="text-ink-secondary"
            >
              <LogOut className="h-3.5 w-3.5" aria-hidden="true" />
              Trocar conta
            </Button>
          </div>
        )}

        <div className="rounded-3xl border border-line bg-surface p-6 sm:p-9 shadow-[0_2px_12px_rgba(15,23,42,0.04)] space-y-7">
          <div className="space-y-1.5">
            <h1 className="font-serif text-2xl sm:text-3xl font-semibold tracking-tight text-ink">
              Complete seu cadastro
            </h1>
            <p className="text-sm text-ink-muted leading-relaxed">
              Precisamos dessas informações uma única vez para emissão de recibos, organização do prontuário e segurança do atendimento.
            </p>
          </div>

          {erro && <Alert variant="danger">{erro}</Alert>}

          <form onSubmit={handleSubmit} className="space-y-8">
            {/* Seção 1: Dados pessoais */}
            <fieldset className="space-y-4">
              <legend className="flex items-center gap-2 font-serif text-lg font-semibold text-ink pb-2 border-b border-line w-full">
                <UserRound className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
                Dados pessoais
              </legend>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                <div>
                  <Label htmlFor="cpf">CPF</Label>
                  <Input
                    type="text"
                    id="cpf"
                    name="cpf"
                    inputMode="numeric"
                    autoComplete="off"
                    required
                    value={formData.cpf}
                    onChange={handleChange}
                    placeholder="000.000.000-00"
                  />
                </div>

                <div>
                  <Label htmlFor="telefoneWhatsApp">Telefone (WhatsApp)</Label>
                  <Input
                    type="tel"
                    id="telefoneWhatsApp"
                    name="telefoneWhatsApp"
                    autoComplete="tel"
                    required
                    value={formData.telefoneWhatsApp}
                    onChange={handleChange}
                    placeholder="(00) 00000-0000"
                  />
                </div>
              </div>

              <div className="sm:max-w-xs">
                <Label htmlFor="dataNascimento">Data de nascimento</Label>
                <Input
                  type="date"
                  id="dataNascimento"
                  name="dataNascimento"
                  required
                  value={formData.dataNascimento}
                  onChange={handleChange}
                />
              </div>
            </fieldset>

            {/* Seção 2: Endereço */}
            <fieldset className="space-y-4">
              <legend className="flex items-center gap-2 font-serif text-lg font-semibold text-ink pb-2 border-b border-line w-full">
                <MapPin className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
                Endereço
              </legend>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
                <div>
                  <Label htmlFor="cep">CEP</Label>
                  <div className="relative">
                    <Input
                      type="text"
                      id="cep"
                      name="cep"
                      inputMode="numeric"
                      autoComplete="postal-code"
                      value={formData.cep}
                      onChange={handleChange}
                      onBlur={handleCepBlur}
                      placeholder="00000-000"
                      className="pr-9"
                    />
                    {statusCep === "buscando" && (
                      <Loader2
                        className="h-4 w-4 animate-spin text-ink-muted absolute right-3 top-1/2 -translate-y-1/2"
                        aria-hidden="true"
                      />
                    )}
                    {statusCep === "encontrado" && (
                      <CheckCircle2
                        className="h-4 w-4 text-sage-text absolute right-3 top-1/2 -translate-y-1/2"
                        aria-hidden="true"
                      />
                    )}
                  </div>
                  {mensagemCep && (
                    <p
                      aria-live="polite"
                      className={`mt-1.5 text-xs ${statusCep === "erro" ? "text-amber-text" : "text-sage-text"}`}
                    >
                      {mensagemCep}
                    </p>
                  )}
                </div>

                <div className="sm:col-span-2">
                  <Label htmlFor="logradouro">Logradouro</Label>
                  <Input
                    type="text"
                    id="logradouro"
                    name="logradouro"
                    autoComplete="street-address"
                    required
                    value={formData.logradouro}
                    onChange={handleChange}
                    placeholder="Rua, Avenida..."
                  />
                </div>
              </div>

              <div className="grid grid-cols-2 sm:grid-cols-6 gap-4">
                <div className="col-span-1 sm:col-span-1">
                  <Label htmlFor="numero">Número</Label>
                  <Input
                    type="text"
                    id="numero"
                    name="numero"
                    required
                    value={formData.numero}
                    onChange={handleChange}
                    placeholder="123"
                  />
                </div>
                <div className="col-span-1 sm:col-span-2">
                  <Label htmlFor="bairro">Bairro</Label>
                  <Input
                    type="text"
                    id="bairro"
                    name="bairro"
                    required
                    value={formData.bairro}
                    onChange={handleChange}
                    placeholder="Bairro"
                  />
                </div>
                <div className="col-span-1 sm:col-span-2">
                  <Label htmlFor="cidade">Cidade</Label>
                  <Input
                    type="text"
                    id="cidade"
                    name="cidade"
                    required
                    value={formData.cidade}
                    onChange={handleChange}
                    placeholder="Cidade"
                  />
                </div>
                <div className="col-span-1 sm:col-span-1">
                  <Label htmlFor="uf">UF</Label>
                  <Input
                    type="text"
                    id="uf"
                    name="uf"
                    maxLength={2}
                    required
                    value={formData.uf}
                    onChange={handleChange}
                    placeholder="SP"
                  />
                </div>
              </div>
            </fieldset>

            {/* Seção 3: Contato de emergência */}
            <fieldset className="space-y-4">
              <legend className="flex items-center gap-2 font-serif text-lg font-semibold text-ink pb-2 border-b border-line w-full">
                <HeartHandshake className="h-4 w-4 text-ink-secondary" aria-hidden="true" />
                Contato de emergência
              </legend>
              <p className="text-xs text-ink-muted -mt-2">
                Alguém de confiança que o consultório possa contatar apenas em situações de urgência.
              </p>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                <div>
                  <Label htmlFor="nomeContatoEmergencia">Nome do contato</Label>
                  <Input
                    type="text"
                    id="nomeContatoEmergencia"
                    name="nomeContatoEmergencia"
                    required
                    value={formData.nomeContatoEmergencia}
                    onChange={handleChange}
                    placeholder="Ex.: Maria Silva (mãe)"
                  />
                </div>

                <div>
                  <Label htmlFor="numeroContatoEmergencia">Telefone do contato</Label>
                  <Input
                    type="tel"
                    id="numeroContatoEmergencia"
                    name="numeroContatoEmergencia"
                    required
                    value={formData.numeroContatoEmergencia}
                    onChange={handleChange}
                    placeholder="(00) 00000-0000"
                  />
                </div>
              </div>
            </fieldset>

            {/* Seção 4: Privacidade e consentimento */}
            <div className="rounded-2xl border border-line bg-surface-subtle/60 p-4 sm:p-5 space-y-3">
              <div className="flex items-start gap-3">
                <input
                  type="checkbox"
                  id="aceiteTermos"
                  name="aceiteTermos"
                  required
                  checked={formData.aceiteTermos}
                  onChange={(e) => setFormData((prev) => ({ ...prev, aceiteTermos: e.target.checked }))}
                  className="mt-0.5 h-5 w-5 shrink-0 rounded border-line-strong accent-brand cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-focus-ring focus-visible:ring-offset-2 focus-visible:ring-offset-surface"
                />
                <label htmlFor="aceiteTermos" className="text-sm text-ink leading-relaxed cursor-pointer">
                  Declaro que li e concordo com a{" "}
                  <Link
                    href="/privacidade"
                    target="_blank"
                    rel="noopener noreferrer"
                    className="inline-flex items-center gap-1 font-semibold text-ink-secondary underline underline-offset-4 hover:text-ink"
                  >
                    Política de Privacidade (LGPD)
                    <ExternalLink className="h-3.5 w-3.5" aria-hidden="true" />
                    <span className="sr-only">(abre em nova aba)</span>
                  </Link>
                  . Compreendo que meus dados sensíveis são armazenados com criptografia para fins estritamente clínicos.
                </label>
              </div>
              <p className="flex items-center gap-1.5 pl-8 text-xs text-ink-muted">
                <ShieldCheck className="h-3.5 w-3.5 text-sage-text shrink-0" aria-hidden="true" />
                Seus dados pessoais e prontuários são protegidos sob sigilo profissional.
              </p>
            </div>

            <div className="space-y-2">
              <Button
                type="submit"
                size="lg"
                variant="primary"
                className="w-full"
                disabled={loading || !formData.aceiteTermos}
              >
                {loading ? (
                  <>
                    <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                    Salvando cadastro...
                  </>
                ) : (
                  "Concluir cadastro e continuar"
                )}
              </Button>
              {!formData.aceiteTermos && (
                <p className="text-xs text-center text-ink-muted">
                  Marque a caixa de consentimento acima para liberar o envio do cadastro.
                </p>
              )}
            </div>
          </form>
        </div>
      </main>
    </div>
  );
}
